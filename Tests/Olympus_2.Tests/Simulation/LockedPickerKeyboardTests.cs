using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Review finding 1 of Phase 6B: outside Draft the method and kernel pickers are a read-only presentation in every workspace (read-only
/// text in the dashed locked style, reachable and announced as read-only), never an enabled box, list or slider that the keyboard can
/// change. Each locked field is focused and sent the arrows, Page Up/Down, Home, End and a typed letter: the set-up and the shown text
/// stay as they were.
/// </summary>
public class LockedPickerKeyboardTests
{
    /// <summary>The keys a box, a list or a slider steps with, plus a letter (a ComboBox jumps to an item by its first letter).</summary>
    private static readonly Key[] Keys = [Key.Down, Key.Up, Key.Right, Key.Left, Key.PageUp, Key.PageDown, Key.Home, Key.End, Key.F4, Key.A];

    public static TheoryData<SimulationLayout, SimulatedStudyState> Cases()
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState>();
        foreach (var layout in LayoutParityTests.BuiltLayouts)
        foreach (var state in new[] { SimulatedStudyState.Running, SimulatedStudyState.Complete, SimulatedStudyState.Failed, SimulatedStudyState.Interrupted })
            data.Add(layout, state);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task Locked_method_and_kernel_fields_are_read_only_text_the_keyboard_cannot_change(SimulationLayout layout, SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state),
            settings: UserSimulationSettings.Default with { Layout = layout, AutoPreview = false, LayoutHintSeen = true });
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = 1920, Height = 1080, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Flyout? flyout = null;
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            Assert.False(study.Setup.IsEditable);
            // SAFIRE-style, so the Strength field shows too (a load, not a user change)
            study.Setup.MethodPicker.Load(ReconstructionMethod.SafireStyle, 3);
            Dispatcher.UIThread.RunJobs();
            var (method, strength, kernel) = (study.Setup.MethodPicker.Method, study.Setup.MethodPicker.Strength, study.Setup.Kernel);

            (var pickers, flyout) = ShowPickers(view, study);
            foreach (var picker in pickers)
            {
                var where = $"{layout} {state} {picker.Name}";
                var fields = picker.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible
                    && c is ComboBox or ListBox or Slider or RadioButton or TextBox).ToList();
                Assert.NotEmpty(fields);
                // never an enabled box, list, slider or segment: read-only text only
                Assert.All(fields, f => Assert.True(f is TextBox { IsReadOnly: true }, $"{where}: {f.GetType().Name} {f.Name} is shown while the set-up is locked"));
                foreach (var field in fields)
                {
                    Assert.True(field.Focusable, $"{where}: {field.Name} can't be reached");
                    var name = AutomationProperties.GetName(field) ?? string.Empty;
                    Assert.Contains("read-only", name, StringComparison.Ordinal);
                    Assert.True(InDashedOutline(field), $"{where}: {field.Name} is not inside a dashed locked outline");
                    var shown = Shown(field);
                    field.Focus();
                    foreach (var key in Keys) Press(field, key);
                    Assert.Equal(shown, Shown(field));
                    Assert.Equal(method, study.Setup.MethodPicker.Method);
                    Assert.Equal(strength, study.Setup.MethodPicker.Strength);
                    Assert.Equal(kernel, study.Setup.Kernel);
                }
            }
        }
        finally
        {
            flyout?.Hide();
            window.Close();
        }
    }

    /// <summary>The locked look: a Panel.SetupLocked around the field (its box dropped) whose dashed outline shows, in the same visual root.</summary>
    private static bool InDashedOutline(Control field) => field.GetVisualAncestors().OfType<Panel>().Any(p => p.Classes.Contains("SetupLocked")
        && p.Children.OfType<Avalonia.Controls.Shapes.Rectangle>().Any(r => r.Classes.Contains("SetupLockedDash") && r.IsEffectivelyVisible));

    /// <summary>What a field shows: its text, its selected item or its value.</summary>
    private static string? Shown(Control field) => field switch
    {
        TextBox box => box.Text,
        SelectingItemsControl list => list.SelectedItem?.ToString(),
        RangeBase range => range.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ToggleButton toggle => toggle.IsChecked?.ToString(),
        _ => null,
    };

    /// <summary>A key as the keyboard sends it to the focused field (down and up), and a typed letter's text.</summary>
    private static void Press(Control field, Key key)
    {
        field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = field });
        field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, Source = field });
        if (key == Key.A) field.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "a", Source = field });
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// The method and kernel pickers of the workspace, each shown as a user reaches it (one named click at most): Set-up in the Ribbon,
    /// the Reconstruct node's inspector in the Pipeline, the console and its kernel readout's flyout in the Instrument (the caller hides
    /// the flyout returned), the edit tray in the Notebook.
    /// </summary>
    internal static (List<UserControl> Pickers, Flyout? Flyout) ShowPickers(StudyScreenView view, StudyScreenViewModel study)
    {
        Flyout? flyout = null;
        var workspace = view.WorkspaceView!;
        switch (workspace.DataContext)
        {
            case PipelineWorkspaceViewModel pipeline:
                pipeline.SelectedNode = pipeline.Nodes.Single(n => n.Stage == PipelineStage.Reconstruct);
                pipeline.IsInspectorOpen = true;
                break;
            case NotebookWorkspaceViewModel notebook:
                notebook.IsKernelTrayOpen = true;
                break;
            case InstrumentWorkspaceViewModel:
                break;
            default:
                study.SelectedSidePanelTab = 0;   // Set-up
                break;
        }
        Dispatcher.UIThread.RunJobs();
        var pickers = workspace.GetVisualDescendants().OfType<UserControl>().Where(c => c is MethodPicker or KernelPicker && c.IsEffectivelyVisible).ToList();
        if (workspace.DataContext is InstrumentWorkspaceViewModel)
        {
            // the console's kernel readout opens the KernelPicker in a flyout
            var readout = workspace.GetVisualDescendants().OfType<ReadoutStepper>().Single(s => s.Name == "KernelStepper")
                .GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReadoutButton");
            flyout = Assert.IsType<Flyout>(readout.Flyout);
            flyout.ShowAt(readout);
            Dispatcher.UIThread.RunJobs();
            pickers.Add(Assert.IsType<KernelPicker>(((flyout.Content as Border)?.Child as ScrollViewer)?.Content));
        }
        Assert.Contains(pickers, p => p is MethodPicker);
        Assert.Contains(pickers, p => p is KernelPicker);
        return (pickers, flyout);
    }
}
