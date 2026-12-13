using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The suite list: the filter bar, the New suite form and one row per test suite. Selecting a row shows the suite in the preview; double-click
/// or Enter on a row opens it (the page's Open Suite).
/// </summary>
public partial class SuiteListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public SuiteListPane()
    {
        InitializeComponent();
        // Enter on a row opens it; seen even when the list box marked the key handled.
        SuiteRows.AddHandler(KeyDownEvent, OnRowsKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
        AttachedToVisualTree += (_, _) => FitModalityColumn();
    }

    /// <summary>
    ///     Makes the Modality column as wide as the widest modality name, so no row cuts it ("Fluoroscopy (C-arm)"): the list only
    ///     realizes the rows on screen, so the shared column alone would size to those. 0 (no application) keeps the design width.
    /// </summary>
    private void FitModalityColumn()
    {
        var widest = Modalities.All.Max(m => ListColumnFit.Text(m));
        if (widest > ModalityHeader.MinWidth) ModalityHeader.MinWidth = widest;
    }

    /// <summary>Opens the selected suite (double-click or Enter on a row) with the page's Open Suite command.</summary>
    internal bool OpenSelected()
    {
        if (DataContext is not SuiteListViewModel { SelectedSuiteRow: not null, OpenCommand: { } open } || !open.CanExecute(null)) return false;
        open.Execute(null);
        return true;
    }

    private void OnRowsDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Only a double-click on a row opens; one on the empty area under the rows does nothing.
        if ((e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is null) return;
        if (OpenSelected()) e.Handled = true;
    }

    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (OpenSelected()) e.Handled = true;
    }
}
