using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>UI/UX wave 6, SRD-05: simulated units and phantoms are edited in a side sheet beside the list, not a modal dialog.</summary>
public class SimRadSideSheetTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    [AvaloniaFact]
    public void Edit_a_Copy_opens_the_unit_in_the_sheet_and_Cancel_closes_it_without_saving()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var builtIn = tab.SelectedUnit!;
        Assert.False(tab.Sheet.IsOpen);

        tab.EditCommand.Execute(null);
        var form = Assert.IsType<EditSimulatedUnitViewModel>(tab.Sheet.Editor);
        Assert.Equal("Edit a Copy", form.DialogTitle);
        Assert.Equal("Save as Mine", form.SaveText);
        Assert.False(form.IsDirty);
        Assert.Same(builtIn, tab.SelectedUnit);   // the list keeps its selection

        form.MAs.Text = "150";
        Assert.True(form.IsDirty);
        form.CancelCommand.Execute(null);
        Assert.False(tab.Sheet.IsOpen);
        Assert.Equal(1, tab.TotalCount);
    }

    [AvaloniaFact]
    public void Save_in_the_sheet_closes_it_and_selects_the_new_unit()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var saved = new List<int>();
        tab.UnitSaved += (_, id) => saved.Add(id);

        tab.NewUnitCommand.Execute(null);
        var form = tab.Sheet.Editor!;
        form.Name = "Teaching CT";
        GlobalConfig.currentUser = Pat;
        try { form.SaveCommand.Execute(null); }
        finally { GlobalConfig.currentUser = null; }
        Dispatcher().RunJobs();

        Assert.False(tab.Sheet.IsOpen);
        Assert.Single(saved);
        Assert.Equal("Teaching CT", tab.SelectedUnit?.Name);
    }

    [AvaloniaFact]
    public void A_phantoms_parameters_open_in_the_sheet_and_a_name_change_marks_it_dirty()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        tab.SelectedPhantom = tab.Phantoms.First(p => p.Parametric is not null);

        tab.NewFromSelectedCommand.Execute(null);
        var form = Assert.IsType<GeneratorParametersViewModel>(tab.Sheet.Editor);
        Assert.Equal("Save as Mine", form.SaveText);
        Assert.False(form.IsDirty);
        form.Name = "My phantom";
        Assert.True(form.IsDirty);
        form.CancelCommand.Execute(null);
        Assert.False(tab.Sheet.IsOpen);
    }

    private static Avalonia.Threading.Dispatcher Dispatcher() => Avalonia.Threading.Dispatcher.UIThread;
}
