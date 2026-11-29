using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>A24-14 (WP-75): the Phantoms tab selects its first row on load, as the Simulated Units tab does.</summary>
public class PhantomsTabFirstRowTests
{
    [AvaloniaFact]
    public void The_first_phantom_is_selected_on_load_and_a_reload_keeps_the_selection()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();

        Assert.NotNull(tab.SelectedPhantom);
        Assert.Same(tab.Phantoms[0], tab.SelectedPhantom);
        Assert.True(tab.HasSelectedPhantom);

        var other = tab.Phantoms.First(r => r.Definition.Key == "water-200");
        tab.SelectedPhantom = other;
        tab.Reload();
        Assert.Equal("water-200", tab.SelectedPhantom!.Definition.Key);
    }
}
