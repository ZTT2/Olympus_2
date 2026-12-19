using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>CAD inspector switcher on <see cref="ShieldingDesignEditorViewModel"/>.</summary>
public class ShieldingCadLayoutTests
{
    [AvaloniaFact]
    public void Inspector_switches_between_selected_and_room_and_returns_on_item_selection()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());

        Assert.True(vm.IsSelectedInspectorShown);
        Assert.False(vm.IsRoomInspectorShown);

        vm.ShowRoomInspectorCommand.Execute(null);
        Assert.True(vm.IsRoomInspectorShown);
        Assert.False(vm.IsSelectedInspectorShown);

        var wall = new FloorplanWall { Name = "Wall A" };
        vm.SelectedFloorplanItem = wall;
        Assert.False(vm.IsRoomInspectorShown);
        Assert.True(vm.IsSelectedInspectorShown);

        vm.OpenFullDetailsTabCommand.Execute(null);
        Assert.Equal(ShieldingDesignEditorViewModel.DetailsTab, vm.SelectedTabIndex);
    }
}
