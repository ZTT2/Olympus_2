using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Method and strength field-level parity (plan step 8.7, 6.12a2): the default reconstruction's method and IR strength join the kernel
/// fields; in every workspace they are visible or one named click away (Ribbon: Set-up's section and the Reconstruct › Method flyout;
/// Pipeline: the Reconstruct node's inspector; Instrument: the console; Notebook: the edit tray), always the Set-up's one view model.
/// </summary>
public partial class LayoutParityTests
{
    /// <summary>The method fields by control name (the Strength box shows for SAFIRE-style and ADMIRE-style).</summary>
    public static IReadOnlyList<string> MethodFields { get; } = ["MethodBox", "StrengthBox"];

    [AvaloniaTheory]
    [InlineData(SimulationLayout.Ribbon)]
    [InlineData(SimulationLayout.Pipeline)]
    [InlineData(SimulationLayout.Instrument)]
    [InlineData(SimulationLayout.Notebook)]
    public async Task Method_and_strength_are_visible_or_one_named_click_away_in_every_workspace(SimulationLayout layout)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = layout, LayoutHintSeen = true });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            var methods = study.Setup.MethodPicker;
            methods.SelectedMethod = methods.Methods.Single(m => m.Method == ReconstructionMethod.SafireStyle);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SAFIRE-style 3", study.Setup.MethodText);

            // the one named click of each workspace
            switch (layout)
            {
                case SimulationLayout.Ribbon:
                    study.SelectedSidePanelTab = 0;   // Set-up
                    break;
                case SimulationLayout.Pipeline:
                    var graph = view.WorkspaceView!.GetVisualDescendants().OfType<StageGraph>().Single();
                    graph.GetVisualDescendants().OfType<ListBoxItem>()
                        .Single(i => AutomationProperties.GetName(i)?.StartsWith("Reconstruct:", StringComparison.Ordinal) == true).IsSelected = true;
                    break;
                case SimulationLayout.Notebook:
                    var tray = view.WorkspaceView!.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "KernelTrayButton");
                    Assert.StartsWith("Default reconstruction kernel ", AutomationProperties.GetName(tray));
                    Toggle(tray);
                    break;
            }
            Dispatcher.UIThread.RunJobs();
            var picker = view.WorkspaceView!.GetVisualDescendants().OfType<MethodPicker>()
                .FirstOrDefault(p => p.IsEffectivelyVisible && ReferenceEquals(p.DataContext, methods));
            Assert.True(picker is not null, $"{layout}: no visible method picker on the Set-up's view model");
            Assert.All(MethodFields, name => Assert.True(picker!.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible),
                $"{layout}: the {name} is not visible"));
            var strength = picker!.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "StrengthBox");
            Assert.Equal("3 · ≈ 67 % of FBP noise (water)", strength.SelectedItem?.ToString());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_ribbons_Reconstruct_tab_names_the_method_picker_one_click_away()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Ribbon });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            Button? button = null;
            foreach (var tabs in view.WorkspaceView!.GetVisualDescendants().OfType<TabControl>().ToList())
                for (var i = 0; i < tabs.ItemCount && button is null; i++)
                {
                    tabs.SelectedIndex = i;
                    Dispatcher.UIThread.RunJobs();
                    button = view.WorkspaceView!.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "RibbonMethod" && b.IsEffectivelyVisible);
                }
            Assert.NotNull(button);
            Assert.Equal("Default reconstruction method FBP", AutomationProperties.GetName(button));
            var flyout = (Flyout)button!.Flyout!;
            flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            try
            {
                var content = Assert.IsType<MethodPicker>(((flyout.Content as Border)?.Child as ScrollViewer)?.Content);
                Assert.Same(study.Setup.MethodPicker, content.DataContext);
                Assert.Contains(content.GetVisualDescendants().OfType<Control>(), c => c.Name == "MethodReadOnly" && c.IsEffectivelyVisible);   // read-only text outside Draft
                Assert.False(study.Setup.MethodPicker.IsEditable);   // Complete: read-only, as the section is
            }
            finally
            {
                flyout.Hide();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally { window.Close(); }
    }
}
