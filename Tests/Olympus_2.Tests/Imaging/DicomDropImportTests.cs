using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Imaging;

/// <summary>Item 13: drop a DICOM folder anywhere on the main window (the unit match, Import DICOM, the shell's drop).</summary>
public class DicomDropImportTests
{
    private static Units Unit(int id, string? serial, string? room = null, int siteId = 1) =>
        new() { id = id, SiteID = siteId, SerialNumber = serial, Room = room, Modality = "CT", Make = "Siemens", Model = "Force" };

    // ------------------------------------------------------------------ matching (pure)

    [Fact]
    public void The_device_serial_finds_its_unit_before_the_station_name()
    {
        var bySerial = Unit(1, "SN-12345");
        var byStation = Unit(2, "CTAWP77");
        Assert.Same(bySerial, SeriesUnitCheck.BestMatch("sn 12345", "CTAWP77", new[] { byStation, bySerial }));
    }

    [Fact]
    public void An_exact_serial_wins_over_one_that_only_holds_it()
    {
        var holds = Unit(1, "CT-123456");
        var exact = Unit(2, "23456");
        Assert.Same(exact, SeriesUnitCheck.BestMatch("23456", null, new[] { holds, exact }));
        Assert.Same(holds, SeriesUnitCheck.BestMatch("123456", null, new[] { holds, Unit(3, "999") }));
    }

    [Fact]
    public void The_station_name_matches_a_units_serial_or_room()
    {
        var room = Unit(1, "SN-1", room: "CT 2");
        Assert.Same(room, SeriesUnitCheck.BestMatch("77777", "ct-2", new[] { Unit(2, "SN-2"), room }));
    }

    [Fact]
    public void No_values_or_no_match_is_no_unit()
    {
        var units = new[] { Unit(1, "SN-12345", room: "CT 2") };
        Assert.Null(SeriesUnitCheck.BestMatch(null, null, units));
        Assert.Null(SeriesUnitCheck.BestMatch("99887", "CTAWP77", units));
        Assert.Null(SeriesUnitCheck.BestMatch("SN-12345", null, Array.Empty<Units>()));
    }

    // ------------------------------------------------------------------ the Import DICOM dialog

    private static async Task<ImportedSeries> CtSeries(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "ct"), 3, size: 16, seriesDescription: "ACR ct");
        var scan = await DicomSeriesLoader.ScanAsync(new[] { Path.Combine(t.Path, "ct") }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    private static readonly Sites[] OneSite = { new() { SiteID = 1, Name = "General" } };

    private static ImportDicomViewModel Dialog(ImportedSeries series, IReadOnlyList<Units> units, TestSession? draft = null, bool canStart = true) =>
        new(new DialogManager(), new[] { series }, units, OneSite, new ImportTestFacts(_ => draft, _ => canStart));

    [AvaloniaFact]
    public async Task A_row_lists_the_series_and_picks_the_unit_its_serial_matches()
    {
        using var t = new TempFolder();
        var match = Unit(2, "SYN-DEVICE");
        var vm = Dialog(await CtSeries(t), new[] { Unit(1, "SN-OTHER"), match });

        var row = Assert.Single(vm.Rows);
        Assert.Equal("ACR ct", row.Description);
        Assert.Contains("CT", row.Detail);
        Assert.Contains("3 images", row.Detail);
        Assert.Same(match, row.SelectedUnit.Unit);
        Assert.Equal("General · CT Siemens Force (SYN-DEVICE)", row.SelectedUnit.Text);
        Assert.Equal(ImportUnitChoice.NoMatch, row.UnitOptions[0]);
        Assert.Equal(3, row.UnitOptions.Count);
    }

    [AvaloniaFact]
    public async Task The_test_is_the_units_draft_else_a_new_test_else_just_save()
    {
        using var t = new TempFolder();
        var series = await CtSeries(t);
        var units = new[] { Unit(1, "SYN-DEVICE") };
        var draft = new TestSession { Id = 7, UnitId = 1, TestDate = new DateTime(2026, 11, 2), Status = TestSession.Draft };

        var withDraft = Assert.Single(Dialog(series, units, draft).Rows);
        Assert.Equal(ImportTestKind.Draft, withDraft.SelectedTest!.Kind);
        Assert.Equal(7, withDraft.SelectedTest.SessionId);
        Assert.Equal("Draft test of 2026-11-02", withDraft.SelectedTest.Text);
        Assert.Equal(new[] { ImportTestKind.Draft, ImportTestKind.NewTest, ImportTestKind.JustSave }, withDraft.TestOptions.Select(o => o.Kind));

        Assert.Equal(ImportTestChoice.NewTest, Assert.Single(Dialog(series, units).Rows).SelectedTest);
        var untestable = Assert.Single(Dialog(series, units, canStart: false).Rows);
        Assert.Equal(ImportTestChoice.JustSave, untestable.SelectedTest);
        Assert.Single(untestable.TestOptions);
    }

    [AvaloniaFact]
    public async Task No_match_offers_no_test_and_Import_asks_for_a_unit()
    {
        using var t = new TempFolder();
        var vm = Dialog(await CtSeries(t), new[] { Unit(1, "SN-OTHER") });
        var row = Assert.Single(vm.Rows);
        Assert.Equal(ImportUnitChoice.NoMatch, row.SelectedUnit);
        Assert.False(row.HasUnit);
        Assert.Empty(row.TestOptions);
        Assert.Null(row.SelectedTest);

        vm.ImportCommand.Execute(null);
        Assert.Equal(ImportDicomViewModel.NoUnitMessage, vm.ValidationMessage);
        Assert.Empty(vm.Result);

        row.SelectedUnit = row.UnitOptions[1];   // the user picks the unit
        Assert.Equal(ImportTestChoice.NewTest, row.SelectedTest);
        vm.ImportCommand.Execute(null);
        var group = Assert.Single(vm.Result);
        Assert.Equal(1, group.Unit.id);
        Assert.Equal(ImportTestChoice.NewTest, group.Test);
        Assert.Same(row.Series, Assert.Single(group.Series));
    }

    // ------------------------------------------------------------------ the shell's drop

    private static async Task<(List<IReadOnlyList<string>> Imports, Window Window)> DropOnShell(string folder)
    {
        var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
        var imports = new List<IReadOnlyList<string>>();
        home.ImportDicom = paths => { imports.Add(paths); return Task.CompletedTask; };
        var view = new HomeView { DataContext = home };
        var window = new Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var data = new DataTransfer();
        var dropped = await window.StorageProvider.TryGetFolderFromPathAsync(folder);
        Assert.NotNull(dropped);
        data.Add(DataTransferItem.CreateFile(dropped));
        view.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, view, new Point(10, 10), KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();
        return (imports, window);
    }

    [AvaloniaFact]
    public async Task A_drop_on_the_shell_imports_the_dropped_paths()
    {
        using var db = TestDatabase.Create();
        TestSupport.TestUsers.SignInAsAdmin(db);
        using var t = new TempFolder();
        try
        {
            var (imports, window) = await DropOnShell(t.Path);
            try
            {
                var paths = Assert.Single(imports);
                Assert.Equal(Path.GetFullPath(t.Path).TrimEnd(Path.DirectorySeparatorChar), Assert.Single(paths).TrimEnd(Path.DirectorySeparatorChar));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public async Task A_client_or_trainee_drop_imports_nothing()
    {
        using var db = TestDatabase.Create();
        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = 99, Username = "someone", AccessLevel = level };
            using var t = new TempFolder();
            try
            {
                var notices = new List<string>();
                void Notice(string title, string message) => notices.Add(message);
                Olympus_2.Services.UserNotices.Raised += Notice;
                try
                {
                    var (imports, window) = await DropOnShell(t.Path);
                    window.Close();
                    Assert.Empty(imports);
                    Assert.Single(notices, m => m == HomeViewModel.ImportNotAllowedMessage);
                }
                finally { Olympus_2.Services.UserNotices.Raised -= Notice; }
            }
            finally { GlobalConfig.currentUser = null; }
        }
    }
}
