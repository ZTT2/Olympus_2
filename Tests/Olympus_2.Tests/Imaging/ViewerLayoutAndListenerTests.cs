using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>Saved viewer layouts (DCM.16) and the viewer's side of the DICOM listener (DCM.19).</summary>
public class ViewerLayoutAndListenerTests
{
    private static ViewerLayout Layout(string name, string modality, int panes = 4) =>
        new(name, modality, panes, true, false, true, ImageCompareMode.SideBySide, 40, 400, "Grey");

    [Fact]
    public void Layouts_are_kept_per_account_replaced_by_name_and_offered_for_their_modality()
    {
        using var t = new TempFolder();
        ViewerLayouts.Save(t.Path, "1", Layout("ACR 4-up", "CT"));
        ViewerLayouts.Save(t.Path, "1", Layout("acr 4-UP", "CT", panes: 2));   // the same name: replaced
        ViewerLayouts.Save(t.Path, "1", Layout("Any", ""));
        ViewerLayouts.Save(t.Path, "2", Layout("Other account", "CT"));

        var mine = ViewerLayouts.Load(t.Path, "1");
        Assert.Equal(2, mine.Count);
        Assert.Equal(2, mine.Single(l => l.Modality == "CT").Panes);
        Assert.Equal(new[] { "acr 4-UP", "Any" }, ViewerLayouts.For(mine, "CT").Select(l => l.Name));
        Assert.Equal(new[] { "Any" }, ViewerLayouts.For(mine, "MR").Select(l => l.Name));

        ViewerLayouts.Delete(t.Path, "1", mine[0]);
        Assert.Single(ViewerLayouts.Load(t.Path, "1"));
        Assert.Single(ViewerLayouts.Load(t.Path, "2"));
    }

    [Fact]
    public void A_damaged_layouts_file_reads_as_no_layouts()
    {
        using var t = new TempFolder();
        System.IO.File.WriteAllText(t.File(ViewerLayouts.FileName), "{ not json");
        Assert.Empty(ViewerLayouts.Load(t.Path, "1"));
        ViewerLayouts.Save(t.Path, "1", Layout("New", "CT"));
        Assert.Single(ViewerLayouts.Load(t.Path, "1"));
    }

    [AvaloniaFact]
    public void Saving_and_applying_a_layout_sets_panes_links_and_compare()
    {
        using var t = new TempFolder();
        using var vm = new DicomViewerViewModel { LayoutsFolder = t.Path };
        vm.Layout = 2;
        vm.SyncSlices = true;
        vm.SyncZoom = false;
        vm.Compare.Mode = ImageCompareMode.Blink;
        vm.NewLayoutName = "Year on year";
        vm.SaveLayoutCommand.Execute(null);
        Assert.Equal(string.Empty, vm.NewLayoutName);
        var saved = Assert.Single(vm.SavedLayouts);
        Assert.Null(saved.WindowCentre);   // no image shown: each series keeps its own window

        vm.Layout = 1;
        vm.SyncSlices = false;
        vm.ApplyLayoutCommand.Execute(saved);
        Assert.Equal(2, vm.Layout);
        Assert.True(vm.SyncSlices);
        Assert.Equal(ImageCompareMode.Blink, vm.Compare.Mode);
        vm.Compare.Mode = ImageCompareMode.SideBySide;

        vm.DeleteLayoutCommand.Execute(saved);
        Assert.False(vm.HasSavedLayouts);
    }

    [AvaloniaFact]
    public async Task The_page_shows_nothing_while_the_listener_is_off_and_imports_a_settled_series()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 3);
        using var listener = new DicomListener();
        using var vm = new DicomViewerViewModel();
        vm.FollowListener(listener);
        Assert.Equal(string.Empty, vm.ListenerStatus);
        Assert.False(vm.IsListenerListening);

        await vm.ImportReceivedAsync(new DicomSeriesSettled(t.Path, "1.2.3", 3));
        Assert.Single(vm.Series);
        vm.FollowListener(null);
    }
}
