using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>UI/UX wave 6, Sim Rad list screen: one header Primary per tab (SRD-01), the filter bars (SRD-03), small thumbnails (SRD-04).</summary>
public class SimRadListTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_header_Primary_follows_the_tab_and_the_Scanner_tab_has_none()
    {
        using var db = TestDatabase.Create();
        using var page = As(() => new SimulationViewModel());

        Assert.Equal("New Study", page.HeaderPrimaryText);
        Assert.Same(page.Studies.NewStudyCommand, page.HeaderPrimaryCommand);
        page.SelectedTab = SimulationViewModel.PhantomsTab;
        Assert.Equal("New Phantom from Selected", page.HeaderPrimaryText);
        Assert.Same(page.Phantoms.NewFromSelectedCommand, page.HeaderPrimaryCommand);
        page.SelectedTab = SimulationViewModel.UnitsTab;
        Assert.Equal("New Simulated Unit", page.HeaderPrimaryText);
        Assert.Same(page.Units.NewUnitCommand, page.HeaderPrimaryCommand);
        page.SelectedTab = SimulationViewModel.ScannerTab;
        Assert.Null(page.HeaderPrimaryText);
        Assert.Null(page.HeaderPrimaryCommand);
    }

    [AvaloniaFact]
    public void Study_state_chips_count_every_study_and_narrow_the_list()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Draft one");
        SimulationPageTests.StudyIn(SimulatedStudyState.Failed, "Failed one");
        SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Done one");
        using var tab = new StudiesTabViewModel(_ => { }, () => { });

        Assert.Equal(3, tab.TotalCount);
        Assert.Equal(1, tab.Filters.Chip("Failed")!.Count);
        Assert.Null(tab.Filters.ResultText);

        tab.Filters.Chip("Failed")!.IsActive = true;
        Assert.Equal(["Failed one"], tab.Studies.Select(r => r.Name));
        tab.Filters.Chip("Draft")!.IsActive = true;   // two states: either one
        Assert.Equal(2, tab.Studies.Count);
        Assert.Equal("2 of 3 studies", tab.Filters.ResultText);
        Assert.Equal(3, tab.TotalCount);

        tab.ClearFilterCommand.Execute(null);
        Assert.Equal(3, tab.Studies.Count);
        Assert.False(tab.HasRunning);
    }

    [AvaloniaFact]
    public void The_units_filter_bar_narrows_to_mine_and_by_modality()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var builtIn = tab.TotalCount;
        Assert.True(builtIn > 0);
        Assert.Equal(builtIn, tab.Filters.Chip("BuiltIn")!.Count);
        Assert.Contains("CT", tab.Filters.Chip(SimulatedUnitsTabViewModel.ModalityChip)!.Options);

        tab.Filters.Chip("Mine")!.IsActive = true;
        Assert.Empty(tab.Units);
        Assert.Null(tab.SelectedUnit);
        tab.Filters.ClearAll();
        tab.Filters.Chip(SimulatedUnitsTabViewModel.ModalityChip)!.Choose("CT");
        Assert.All(tab.Units, u => Assert.Equal("CT", u.Modality));
        Assert.NotNull(tab.SelectedUnit);
    }

    [AvaloniaFact]
    public void The_phantoms_filter_bar_searches_and_New_Phantom_from_Selected_needs_a_parametric_phantom()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        Assert.Equal(tab.Phantoms.Count, tab.TotalCount);

        tab.SelectedPhantom = tab.Phantoms.First(p => p.Parametric is not null);
        Assert.True(tab.NewFromSelectedCommand.CanExecute(null));

        tab.Filters.SearchText = "no phantom is called this";
        Assert.Empty(tab.Phantoms);
        Assert.Null(tab.SelectedPhantom);
        Assert.False(tab.NewFromSelectedCommand.CanExecute(null));
        Assert.True(tab.TotalCount > 0);
    }

    [AvaloniaFact]
    public async Task Row_thumbnails_are_decoded_at_the_tile_width_not_full_size()
    {
        var folder = Directory.CreateTempSubdirectory("olympus-thumb-");
        try
        {
            var path = Path.Combine(folder.FullName, "big.png");
            using (var big = new WriteableBitmap(new PixelSize(512, 512), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                big.Save(path, new PngBitmapEncoderOptions());

            using var small = await StudiesTabViewModel.LoadBitmapAsync(path, StudiesTabViewModel.ThumbnailDecodeWidth);
            Assert.NotNull(small);
            Assert.Equal(StudiesTabViewModel.ThumbnailDecodeWidth, small.PixelSize.Width);
            Assert.Null(await StudiesTabViewModel.LoadBitmapAsync(Path.Combine(folder.FullName, "gone.png"), 96));
        }
        finally { folder.Delete(recursive: true); }
    }
}
