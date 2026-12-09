using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Simulation;
using ShadUI;

namespace Olympus_2.Views.Simulation;

/// <summary>
/// The Simulation page (see <see cref="SimulationViewModel"/>). Its keys (plan §3.10, step 6.9c) besides Ctrl+1/2/3 in the markup:
/// Ctrl+N the header's Primary for the tab (New Study, New Phantom from Selected, New Simulated Unit), F5 reloads the tab or the study on screen, Enter opens the study selected on the Studies tab. They act only on
/// a key nothing inside handled first (the lists' own shortcuts, a text box, a button, the viewer), so a key never acts twice; a key pressed inside an open dialog (the DialogHost is a child of this page) belongs to the dialog.
/// </summary>
public partial class SimulationView : UserControl
{
    public SimulationView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not SimulationViewModel vm) return;
        if (e.Source is Visual source && source.FindAncestorOfType<DialogHost>() is not null) return;
        var command = e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta;
        var plain = e.KeyModifiers == KeyModifiers.None;
        if (command && e.Key == Key.N) e.Handled = Run(vm.NewFromKeysCommand);
        else if (command && e.Key == Key.D) e.Handled = Run(vm.DuplicateSelectedCommand);
        else if (plain && e.Key == Key.F5) e.Handled = Run(vm.RefreshCommand);
        else if (plain && e.Key == Key.Enter && e.Source is not (TextBox or Button or ComboBox or ListBoxItem)) e.Handled = Run(vm.OpenSelectedCommand);
    }

    private static bool Run(System.Windows.Input.ICommand command)
    {
        if (!command.CanExecute(null)) return false;
        command.Execute(null);
        return true;
    }
}
