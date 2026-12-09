using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Leaving the Simulation page with unsaved changes in a side sheet asks first; with none it leaves at once.</summary>
public class SimRadLeaveGuardTests
{
    [AvaloniaFact]
    public void A_dirty_unit_sheet_holds_the_page_and_a_clean_one_does_not()
    {
        using var db = TestDatabase.Create();
        using var page = new SimulationViewModel();
        var left = 0;
        Assert.True(page.TryLeave(() => left++));

        page.Units.EditCommand.Execute(null);
        Assert.True(page.TryLeave(() => left++));   // open but unchanged
        page.Units.Sheet.Editor!.MAs.Text = "150";
        Assert.True(page.SheetIsDirty);

        Assert.False(page.TryLeave(() => left++));   // asks Discard / Keep Editing
        Assert.Equal(0, left);
        Assert.True(page.Units.Sheet.IsOpen);
    }
}
