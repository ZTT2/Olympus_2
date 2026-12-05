using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The DICOM Viewer's live MPR (D251): open, linked crosshair, slab, close.</summary>
public class ViewerMprTests
{
    public ViewerMprTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<DicomViewerViewModel> ViewerWithCt(TempFolder t, int slices = 8)
    {
        SyntheticDicom.WriteCtSeries(t.Path, slices, seriesDescription: "Chest");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        return vm;
    }

    private static Task Rendered(DicomViewerViewModel vm) => Task.WhenAll(vm.Panes.Select(p => p.LoadTask));

    [AvaloniaFact]
    public async Task Mpr_opens_three_linked_planes_and_a_mip()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t);

        await vm.OpenMprCommand.ExecuteAsync(null);
        await Rendered(vm);

        Assert.True(vm.IsMprOpen, vm.StatusText);
        Assert.Equal(4, vm.Panes.Count);
        Assert.Equal(new[] { MprOrientation.Axial, MprOrientation.Coronal, MprOrientation.Sagittal, MprOrientation.Coronal },
            vm.Panes.Select(p => p.MprOrientation));
        Assert.True(vm.Panes[3].IsMprProjection);
        Assert.All(vm.Panes, p => Assert.NotNull(p.Frame));
        Assert.All(vm.Panes, p => Assert.True(p.IsFrameCurrent));
        Assert.Contains("Coronal", vm.Panes[1].Title);
    }

    [AvaloniaFact]
    public async Task Paging_one_plane_moves_the_crosshair_for_the_others()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t);
        await vm.OpenMprCommand.ExecuteAsync(null);
        await Rendered(vm);
        var session = vm.MprSession!;
        var before = session.Crosshair.Centre;

        vm.Panes[1].Step(5);   // page the coronal
        await Rendered(vm);

        Assert.NotEqual(before.Y, session.Crosshair.Centre.Y);
        Assert.Equal(before.Z, session.Crosshair.Centre.Z, 6);
        Assert.NotNull(vm.Panes[0].MprPlane!.Intersection(session.PlaneFor(MprOrientation.Coronal)));
    }

    [AvaloniaFact]
    public async Task A_slab_choice_reaches_the_session()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t);
        await vm.OpenMprCommand.ExecuteAsync(null);

        vm.SelectedMprSlab = vm.MprSlabOptions.Single(o => o.Mm == 10);
        vm.SelectedMprSlabMode = vm.MprSlabModeOptions.Single(o => o.Mode == MprSlabMode.Maximum);
        await Rendered(vm);

        Assert.Equal(10, vm.MprSession!.SlabMm);
        Assert.Equal(MprSlabMode.Maximum, vm.MprSession.SlabMode);
    }

    [AvaloniaFact]
    public async Task Closing_mpr_shows_the_series_again_in_the_old_layout()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t);
        await vm.OpenMprCommand.ExecuteAsync(null);
        await Rendered(vm);

        vm.CloseMprCommand.Execute(null);
        await vm.Panes[0].LoadTask;

        Assert.False(vm.IsMprOpen);
        Assert.Single(vm.Panes);
        Assert.False(vm.Panes[0].IsMpr);
        Assert.Equal("Chest", vm.Panes[0].Series!.Description);
    }

    [AvaloniaFact]
    public async Task Loading_another_series_into_every_pane_ends_the_mpr()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t);
        await vm.OpenMprCommand.ExecuteAsync(null);
        await Rendered(vm);

        vm.Layout = 1;
        Assert.True(vm.IsMprOpen);   // the axial plane is still shown

        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);

        Assert.False(vm.IsMprOpen);
    }

    [AvaloniaFact]
    public async Task A_series_too_short_for_mpr_says_why()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await ViewerWithCt(t, slices: 2);

        await vm.OpenMprCommand.ExecuteAsync(null);

        Assert.False(vm.IsMprOpen);
        Assert.Contains("at least 3", vm.StatusText);
    }
}
