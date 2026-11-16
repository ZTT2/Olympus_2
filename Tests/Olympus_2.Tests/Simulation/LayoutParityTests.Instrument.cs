using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Olympus_2.Views.Simulation.Workspaces;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Kernel field-level parity in the Instrument console (step 6.12d, the Siemens-kernels addendum's 6.12c–e amendment): the default
/// reconstruction's kernel name and resolution index are on the console as a readout stepper, and its readout is one named click from
/// the full KernelPicker (family, type, sub-type, index, name) in a flyout, bound to the same view model as Set-up's.
/// </summary>
public partial class LayoutParityTests
{
    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Draft)]
    [InlineData(SimulatedStudyState.Complete)]
    public void Every_kernel_field_is_on_the_Instrument_console_or_one_named_click_away(SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Instrument });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            Assert.IsType<InstrumentWorkspaceView>(view.WorkspaceView);
            var picker = Assert.IsType<KernelPickerViewModel>(study.Setup.KernelPicker);
            var stepper = view.WorkspaceView!.GetVisualDescendants().OfType<ReadoutStepper>().Single(s => s.Name == "KernelStepper");
            Assert.True(stepper.IsEffectivelyVisible, $"{state}: the kernel's readout stepper is not visible");
            // the name and the index on the console itself
            Assert.Equal(picker.Index, stepper.Value);
            var name = AutomationProperties.GetName(stepper);
            Assert.StartsWith("Kernel: " + study.Setup.Kernel, name);
            Assert.Contains("index", name, StringComparison.OrdinalIgnoreCase);

            // the readout is a named button whose flyout is the full KernelPicker (one named click)
            var readout = stepper.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReadoutButton");
            Assert.True(readout.IsEffectivelyVisible);
            Assert.Equal(name, AutomationProperties.GetName(readout));
            var flyout = Assert.IsType<Flyout>(readout.Flyout);
            flyout.ShowAt(readout);
            Dispatcher.UIThread.RunJobs();
            try
            {
                var content = Assert.IsType<KernelPicker>(((flyout.Content as Border)?.Child as ScrollViewer)?.Content);
                Assert.Same(picker, content.DataContext);
                Assert.All(KernelFields(state == SimulatedStudyState.Draft), field => Assert.True(content.GetVisualDescendants().OfType<Control>().Any(c => c.Name == field && c.IsEffectivelyVisible),
                    $"{state}: the flyout's {field} is not visible"));
            }
            finally
            {
                flyout.Hide();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_kernel_stepper_steps_the_Set_up_kernels_index_in_Draft_and_not_once_acquired()
    {
        using var db = TestDatabase.Create();
        // no Auto Preview: the stepped kernel must not start a real preview job (a test that clears the cache in parallel would see it)
        using var draft = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Instrument, AutoPreview = false });
        var view = new StudyScreenView { DataContext = draft };
        var window = Show(view);
        try
        {
            var picker = draft.Setup.KernelPicker!;
            var stepper = view.WorkspaceView!.GetVisualDescendants().OfType<ReadoutStepper>().Single(s => s.Name == "KernelStepper");
            var index = picker.Index;
            var kernel = draft.Setup.Kernel;
            stepper.Focus();
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(index + 1, picker.Index);
            Assert.NotEqual(kernel, draft.Setup.Kernel);
            Assert.Equal(picker.KernelName, draft.Setup.Kernel);
            Assert.Equal(draft.Setup.Kernel, stepper.ValueText);
        }
        finally { window.Close(); }

        using var done = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Done"),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Instrument });
        view = new StudyScreenView { DataContext = done };
        window = Show(view);
        try
        {
            var stepper = view.WorkspaceView!.GetVisualDescendants().OfType<ReadoutStepper>().Single(s => s.Name == "KernelStepper");
            var index = done.Setup.KernelPicker!.Index;
            Assert.True(stepper.IsReadOnly);
            Assert.False(stepper.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "IncreaseButton").IsEffectivelyVisible);
            stepper.Focus();
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(index, done.Setup.KernelPicker!.Index);
        }
        finally { window.Close(); }
    }
}
