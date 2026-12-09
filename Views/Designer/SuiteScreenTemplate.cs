using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Olympus_2.ViewModels;

namespace Olympus_2.Views.Designer;

/// <summary>
/// Builds the view of one Test Suites screen (TST-03, performance rule P8): the designer frame's screen host shows a
/// <see cref="SuiteScreenSlot"/> through this template, so only the screen on view exists and a hidden screen keeps no live
/// bindings. Each view binds to the page or to the page's view model it shows (the draft, the scope, the input pages), so a
/// new draft on the same screen reaches the view without building it again. Selection lives in the view models.
/// </summary>
public sealed class SuiteScreenTemplate : IDataTemplate
{
    public bool Match(object? data) => data is SuiteScreenSlot;

    public Control? Build(object? param)
    {
        if (param is not SuiteScreenSlot slot) return null;
        var (view, path) = slot.Screen switch
        {
            SuiteScreen.Outline => ((Control)new SuiteDraftPane(), nameof(TestSuitesViewModel.Draft)),
            SuiteScreen.Scope => (new ScopePane(), nameof(TestSuitesViewModel.Scope)),
            SuiteScreen.InputPages => (new InputPagesScreen(), nameof(TestSuitesViewModel.InputPages)),
            SuiteScreen.Preview => (new PreviewScreen(), null),
            SuiteScreen.Problems => (new ProblemsScreen(), null),
            SuiteScreen.EditTest => (new EditTestScreen(), null),
            _ => ((Control?)null, null)
        };
        if (view is null) return null;
        if (path is null) view.DataContext = slot.Page;
        else view[!StyledElement.DataContextProperty] = new Binding(path) { Source = slot.Page };
        return view;
    }
}
