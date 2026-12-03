using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>An imaging order on the console (D162): findings and Open images once Sim Rad's series is there.</summary>
public sealed class SimMedImagingRowsTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "olympus-simmed-images-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private sealed class FakeSimRad(Func<SimImagingResult?> make) : ISimImagingProvider
    {
        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(make());
    }

    private static SimMedViewModel Console(ISimImagingProvider imaging)
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25), imaging);
    }

    private static void Advance(SimMedViewModel vm, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 0.25)
        {
            vm.Monitor.Advance(0.25);
            vm.Tick();
        }
    }

    [Fact]
    public async Task A_finished_order_shows_its_findings_and_opens_its_images()
    {
        using SimMedViewModel vm = Console(new FakeSimRad(() => new SimImagingResult(_folder, "Baseline phantom.")));
        IReadOnlyList<string>? opened = null;
        vm.OpenImagesInViewer = paths => { opened = paths; return Task.CompletedTask; };
        vm.Physiology.OrderImaging(ImagingStudies.Find("ct-head")!);

        Advance(vm, 60);
        Assert.False(Assert.Single(vm.ImagingOrderRows).CanOpen); // on the table
        Advance(vm, 121);

        var row = Assert.Single(vm.ImagingOrderRows);
        Assert.Equal("Images ready", row.Status);
        Assert.Equal("Baseline phantom.", row.Findings);
        Assert.True(row.CanOpen);
        row.OpenImages!.Execute(null);
        await Task.Yield();
        Assert.Equal([_folder], opened);
        Assert.Equal(SimMedWorkspace.Imaging, vm.Workspace);   // Open images lands in the Imaging workspace (D183)
        Assert.Equal(ImagingStudies.Find("ct-head")!.Name, vm.ShownImagesTitle);
    }

    [Fact]
    public async Task With_Imaging_in_its_window_open_images_brings_that_window_forward()
    {
        using SimMedViewModel vm = Console(new FakeSimRad(() => new SimImagingResult(_folder)));
        vm.OpenImagesInViewer = _ => Task.CompletedTask;
        var requested = new List<SimMedPanel>();
        vm.PopOutCommand.Execute(SimMedPanel.Imaging);
        vm.PanelWindowRequested += (_, p) => requested.Add(p);
        vm.Physiology.OrderImaging(ImagingStudies.Find("ct-head")!);
        Advance(vm, 181);

        Assert.Single(vm.ImagingOrderRows).OpenImages!.Execute(null);
        await Task.Yield();
        Assert.Equal([SimMedPanel.Imaging], requested);
        Assert.Equal(SimMedWorkspace.Run, vm.Workspace);
    }

    [Fact]
    public void No_open_button_when_there_are_no_images_or_the_folder_is_gone()
    {
        using SimMedViewModel vm = Console(new FakeSimRad(() => new SimImagingResult(Path.Combine(_folder, "swept"))));
        vm.Physiology.OrderImaging(ImagingStudies.Find("ct-head")!);
        Advance(vm, 181);
        var row = Assert.Single(vm.ImagingOrderRows);
        Assert.Equal("Images ready", row.Status);
        Assert.False(row.CanOpen);
        Assert.False(row.HasFindings);
    }
}
