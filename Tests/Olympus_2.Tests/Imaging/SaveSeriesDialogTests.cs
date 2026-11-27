using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Imaging;

/// <summary>The Save to unit… / Add image series… dialog (plan B, Task B5).</summary>
public class SaveSeriesDialogTests
{
    public SaveSeriesDialogTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ImportedSeries> CtSeries(TempFolder t, string name = "ct", int slices = 2)
    {
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, name), slices, size: 16, seriesDescription: "ACR " + name);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { Path.Combine(t.Path, name) }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    private static async Task<ImportedSeries> UsSeries(TempFolder t)
    {
        var folder = Path.Combine(t.Path, "us");
        Directory.CreateDirectory(folder);
        new DicomFile(SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: true)).Save(Path.Combine(folder, "us.dcm"));
        var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    /// <summary>A site with an x-ray unit whose serial matches the synthetic device serial.</summary>
    private static Units MatchingUnit(TestDatabase db) => db.AddSiteAndUnit(serial: "SYN-DEVICE").Unit;

    private static SaveSeriesViewModel Dialog(IReadOnlyList<ImportedSeries> series, SaveSeriesContext? context = null) =>
        new(new DialogManager(), series, context);

    [AvaloniaFact]
    public async Task Unit_is_preselected_by_device_serial()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit(siteName: "Other Hospital", serial: "SN-OTHER");
        var unit = MatchingUnit(db);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        Assert.Equal(unit.id, vm.SelectedUnit?.id);
        Assert.Equal(unit.SiteID, vm.SelectedSite?.SiteID);
    }

    [AvaloniaFact]
    public async Task Test_series_needs_phantom_tick()
    {
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        vm.IsTestSeries = true;
        vm.IsPhantomConfirmed = false;
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Tick “This is a phantom / QA acquisition” to save a test series.", vm.ValidationMessage);
        Assert.Empty(ImageSeriesManager.ForUnit(vm.SelectedUnit!.id!.Value));
    }

    [AvaloniaFact]
    public async Task Artifact_needs_description()
    {
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        vm.IsArtifactRecord = true;
        vm.Description = "  ";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Describe the artifact or image quality problem.", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public async Task Blackout_required_blocks_save()
    {
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await UsSeries(t) });
        vm.IsArtifactRecord = true;
        vm.Description = "Reverberation artifact";
        var row = Assert.Single(vm.Rows);
        Assert.True(row.NeedsBlackout);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal($"Black out burned-in text first: {row.Title}.", vm.ValidationMessage);

        // Once the black-out is done the series saves.
        vm.BlackoutEditor = r => Task.FromResult<BlackoutPlan?>(new BlackoutPlan(
            DicomBlackout.SuggestFromUltrasoundRegions(SyntheticDicom.UltrasoundSlice(null, true)), new Dictionary<int, IReadOnlyList<BlackoutRect>>()));
        await vm.BlackOutCommand.ExecuteAsync(row);
        Assert.True(row.BlackoutDone);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(vm.ValidationMessage);
        var saved = Assert.Single(ImageSeriesManager.ForUnit(vm.SelectedUnit!.id!.Value));
        Assert.True(saved.BlackedOut);
        Assert.Equal(SeriesKinds.Artifact, saved.Kind);
    }

    [AvaloniaFact]
    public async Task Baseline_tick_shows_the_one_it_replaces()
    {
        using var db = TestDatabase.Create();
        var unit = MatchingUnit(db);
        var old = ImageSeriesManagerTests.Register(unit.id!.Value, scanSetting: "Daily water");
        ImageSeriesManager.SetBaseline(old, new DateTime(2025, 3, 4));
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        var row = Assert.Single(vm.Rows);
        row.ScanSetting = "Daily water";
        Assert.True(string.IsNullOrEmpty(row.ReplacesBaselineText));
        row.MarkBaseline = true;
        Assert.Equal("Replaces the baseline of 4 Mar 2025", row.ReplacesBaselineText);
        row.ScanSetting = "ACR – Adult Head";
        Assert.Equal("First baseline for this scan setting", row.ReplacesBaselineText);
    }

    [AvaloniaFact]
    public async Task Ct_unit_offers_ct_default_protocol_names()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit(serial: "SN-XR");
        var ct = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.CT, "GE", "Revolution", "SYN-DEVICE", null);
        ImageSeriesManagerTests.Register(ct.id!.Value, scanSetting: "Weekly QA");
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        Assert.Equal(ct.id, vm.SelectedUnit?.id);
        foreach (var p in CtProtocols.All) Assert.Contains("ACR – " + p.Name, vm.ScanSettingOptions);
        Assert.Contains("Daily water", vm.ScanSettingOptions);
        Assert.Contains("Weekly QA", vm.ScanSettingOptions);
    }

    [AvaloniaFact]
    public async Task Signed_session_needs_amendment_reason()
    {
        using var db = TestDatabase.Create();
        var unit = MatchingUnit(db);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) });
        vm.IsPhantomConfirmed = true;
        vm.SelectedSession = vm.Sessions.Single(s => s.Id == session.Id);
        Assert.True(vm.ShowAmendmentReason);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Enter an amendment reason: this test is signed.", vm.ValidationMessage);
        vm.AmendmentReason = "Images added after signing";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(vm.ValidationMessage);
        Assert.Equal(session.Id, Assert.Single(ImageSeriesManager.ForSession(session.Id!.Value)).TestSessionId);
    }

    [AvaloniaFact]
    public async Task Save_registers_each_included_series()
    {
        using var db = TestDatabase.Create();
        var unit = MatchingUnit(db);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t, "a"), await CtSeries(t, "b"), await CtSeries(t, "c") });
        vm.IsPhantomConfirmed = true;
        vm.Rows[0].ScanSetting = "ACR – Adult Head";
        vm.Rows[1].ScanSetting = "Daily water";
        vm.Rows[1].MarkBaseline = true;
        vm.Rows[2].Include = false;
        vm.SelectedSession = vm.Sessions.Single(s => s.Id == session.Id);
        vm.Tests.First().IsSelected = true;
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(vm.ValidationMessage);
        Assert.Equal(2, vm.Result.Count);
        var saved = ImageSeriesManager.ForUnit(unit.id!.Value);
        Assert.Equal(2, saved.Count);
        Assert.All(saved, s => Assert.Equal(session.Id, s.TestSessionId));
        Assert.True(saved.Single(s => s.ScanSetting == "Daily water").IsBaseline);
        Assert.Equal(new[] { vm.Tests.First().Id }, ImageSeriesManager.LinkedTests(saved[0].Id));
        Assert.Equal("Saved", vm.Rows[0].Status);
        Assert.NotEqual("Saved", vm.Rows[2].Status);
    }

    [AvaloniaFact]
    public async Task Context_locks_unit_session_and_kind()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit(serial: "SN-CONTEXT");
        MatchingUnit(db);   // another unit that would match by serial
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t) }, new SaveSeriesContext(unit.id!.Value, session.Id, SeriesKinds.Test));
        Assert.True(vm.IsContextLocked);
        Assert.Equal(unit.id, vm.SelectedUnit?.id);
        Assert.Equal(site.SiteID, vm.SelectedSite?.SiteID);
        Assert.Equal(session.Id, vm.SelectedSession?.Id);
        Assert.True(vm.IsTestSeries);
    }

    [AvaloniaFact]
    public async Task Save_dialog_view_opens()
    {
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var vm = Dialog(new[] { await CtSeries(t), await UsSeries(t) });
        var window = new Window { Width = 1100, Height = 900, Content = new SaveSeriesView { DataContext = vm } };
        window.Show();
        vm.IsArtifactRecord = true;
        vm.IsTestSeries = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Close();
        Assert.NotEmpty(vm.PreviewText);
    }

    [AvaloniaFact]
    public async Task The_preview_lists_siemens_reconstruction_elements_as_kept()
    {
        // D102 (Q22): a go.Top-like series keeps Siemens' method and strength; the subtitle says so.
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var folder = Path.Combine(t.Path, "siemens");
        Directory.CreateDirectory(folder);
        new DicomFile(SiemensReconstructionFixture.With(SyntheticDicom.CtSlice(size: 16))).Save(Path.Combine(folder, "s.dcm"));
        var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        var vm = Dialog(new[] { Assert.Single(scan.Series) });
        var kept = Assert.Single(vm.PreviewText.Split(Environment.NewLine), l => l.StartsWith("Kept: ", StringComparison.Ordinal));
        Assert.Contains("Reconstruction method (0029,1011)", kept);
        Assert.Contains("Reconstruction strength (0029,1043)", kept);
        Assert.Contains("Private creator (0029,0010)", kept);
        Assert.Contains("reconstruction method and strength", vm.Subtitle);
    }

    /// <summary>
    /// A18-22 (not reproduced, closed with this test): the finding feared that a save error of a type the dialog does
    /// not list would escape with no message. Damaged files of several kinds (a header that claims more pixels than the
    /// file holds, a truncated or garbage file, missing pixel data) all fail with a type it lists. A failure is shown
    /// on the row and in the dialog, nothing is registered, and the dialog stays open for another try.
    /// </summary>
    [AvaloniaFact]
    public async Task A_save_that_fails_on_a_damaged_file_shows_a_message_and_keeps_the_dialog_open()
    {
        using var db = TestDatabase.Create();
        MatchingUnit(db);
        using var t = new TempFolder();
        var series = await CtSeries(t);
        // The file changes on disk after the import: its header now claims more rows than its pixels hold.
        var path = series.Slices[0].FilePath;
        var file = DicomFile.Open(path, FileReadOption.ReadAll);
        file.Dataset.AddOrUpdate(DicomTag.Rows, (ushort)64);
        using (var copy = new MemoryStream())
        {
            file.Save(copy);
            File.WriteAllBytes(path, copy.ToArray());
        }

        var dialogs = new DialogManager();
        dialogs.Register<SaveSeriesView, SaveSeriesViewModel>();
        var vm = new SaveSeriesViewModel(dialogs, new[] { series });
        var window = new Window { Width = 1300, Height = 1000, Content = new DialogHost { Manager = dialogs } };
        window.Show();
        try
        {
            var closed = false;
            dialogs.CreateDialog(vm).WithSuccessCallback(_ => closed = true).Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            vm.IsArtifactRecord = true;
            vm.Description = "Streaks";
            var row = Assert.Single(vm.Rows);
            row.ScanSetting = "Head";
            vm.BlackoutEditor = _ => Task.FromResult<BlackoutPlan?>(new BlackoutPlan(new[] { new BlackoutRect(0, 0, 64, 64) },
                new Dictionary<int, IReadOnlyList<BlackoutRect>>()));
            await vm.BlackOutCommand.ExecuteAsync(row);
            await vm.SaveCommand.ExecuteAsync(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Equal("Not saved", row.Status);
            Assert.StartsWith($"{row.Title}: ", vm.ValidationMessage);
            Assert.True(vm.ValidationMessage!.Length > row.Title.Length + 2);
            Assert.Empty(vm.Result);
            Assert.False(vm.IsSaving);
            Assert.Empty(ImageSeriesManager.ForUnit(vm.SelectedUnit!.id!.Value));
            Assert.False(closed);
            Assert.Contains(window.GetVisualDescendants(), v => v is SaveSeriesView { DataContext: SaveSeriesViewModel shown } && ReferenceEquals(shown, vm));
        }
        finally { window.Close(); }
    }
}
