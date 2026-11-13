using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The viewer's colour LUT: the active pane's choice, the ribbon's and the context menu's, and the PNG export.</summary>
public class ViewerLutTests
{
    public ViewerLutTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A viewer with a CT series open in pane 1 and a second pane; pane 1 is active.</summary>
    private static async Task<DicomViewerViewModel> TwoPaneViewer(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        vm.Layout = 2;
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    private static ColourLut Lut(DicomViewerViewModel vm, string name) => vm.LutOptions.Single(l => l.Name == name);

    [AvaloniaFact]
    public async Task Selected_lut_follows_the_active_pane()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var first = vm.Panes[0];
        var second = vm.Panes[1];
        first.Lut = Lut(vm, "Rainbow");
        second.Lut = Lut(vm, "Jet");

        Assert.Equal("Rainbow", vm.SelectedLut.Name);
        vm.ActivePane = second;
        Assert.Equal("Jet", vm.SelectedLut.Name);
        vm.ActivePane = first;
        Assert.Equal("Rainbow", vm.SelectedLut.Name);
    }

    [AvaloniaFact]
    public async Task Selected_lut_notifies_when_the_active_pane_or_its_lut_changes()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var first = vm.Panes[0];
        var second = vm.Panes[1];
        var notified = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DicomViewerViewModel.SelectedLut)) notified++; };

        vm.ActivePane = second;
        Assert.True(notified > 0);

        // A pane that is not active changes its LUT: the ribbon's choice is not that pane's, so nothing is raised.
        var before = notified;
        first.Lut = Lut(vm, "Bone");
        Assert.Equal(before, notified);

        second.Lut = Lut(vm, "Cool");
        Assert.True(notified > before);
    }

    [AvaloniaFact]
    public async Task Set_lut_changes_the_active_pane_only()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var first = vm.Panes[0];
        var second = vm.Panes[1];
        vm.ActivePane = first;

        vm.SetLutCommand.Execute(Lut(vm, "Hot Iron"));

        Assert.Equal("Hot Iron", first.Lut.Name);
        Assert.Equal(ColourLuts.Grey.Name, second.Lut.Name);

        vm.SetLutCommand.Execute(null);
        Assert.Equal("Hot Iron", first.Lut.Name);
    }

    [AvaloniaFact]
    public async Task The_context_menu_has_a_colour_group_with_exactly_one_checked_lut()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var pane = vm.Panes[0];
        pane.Lut = Lut(vm, "Jet");

        var entries = ViewerContextMenu.Build(vm, pane, under: null);
        var colour = entries.Single(e => e.Label == ViewerContextMenu.ColourLabel).Children!;

        Assert.Equal(vm.LutOptions.Select(l => l.Name), colour.Select(e => e.Label));
        Assert.Equal("Jet", Assert.Single(colour, e => e.IsChecked).Label);
    }

    [AvaloniaFact]
    public async Task A_colour_menu_entry_sets_the_lut_on_the_active_pane()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var pane = vm.Panes[0];
        vm.ActivePane = pane;

        ViewerContextMenu.Build(vm, pane, under: null).Single(e => e.Label == ViewerContextMenu.ColourLabel)
            .Children!.Single(e => e.Label == "Bone").Run();

        Assert.Equal("Bone", pane.Lut.Name);
        Assert.Equal("Bone", vm.SelectedLut.Name);
        Assert.Equal(ColourLuts.Grey.Name, vm.Panes[1].Lut.Name);
    }

    [AvaloniaFact]
    public async Task Png_export_uses_the_active_panes_lut()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await TwoPaneViewer(t);
        var pane = vm.Panes[0];
        pane.Lut = Lut(vm, "Rainbow");

        var png = vm.BuildPng()!;
        var expected = ImageRenderer.RenderPng(pane.Frame!, pane.Window, pane.Invert, pane.Annotations.ToList(),
            vm.ExportImageText(), scale: 2, lut: pane.Lut);
        Assert.Equal(expected, png);

        pane.Lut = ColourLuts.Grey;
        Assert.NotEqual(png, vm.BuildPng());
    }
}
