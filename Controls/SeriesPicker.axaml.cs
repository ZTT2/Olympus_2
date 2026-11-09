using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Controls;

/// <summary>
/// The series picker in the ribbon's Series group: a button showing the active pane's series, whose dropdown lists the
/// imported series (series rows) and the slices of an expanded series (slice rows). Choosing a series opens it in the
/// active pane and closes the dropdown; choosing a slice shows it and keeps the dropdown open, so several can be tried.
/// No dragging from here: a drag out of a light-dismiss dropdown is unreliable, so dragging stays on the series list.
/// </summary>
public partial class SeriesPicker : UserControl
{
    /// <summary>True when the values are equal in pairs (0 = 1, 2 = 3, …): marks the active series and slice.</summary>
    public static readonly IMultiValueConverter PairsEqual = new PairsEqualConverter();

    public SeriesPicker()
    {
        InitializeComponent();
        Flyout.Opened += (_, _) => ScrollActiveSeriesIntoView();
    }

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    /// <summary>The dropdown (a flyout has no generated field: it is not a control).</summary>
    private FlyoutBase Flyout => PickerButton.Flyout!;

    private void ScrollActiveSeriesIntoView()
    {
        if (Vm is not { ActiveSeriesItem: { } item } vm) return;
        var row = vm.PickerRows.OfType<SeriesRow>().FirstOrDefault(r => ReferenceEquals(r.Item, item));
        if (row is not null) PickerList.ScrollIntoView(row);
    }

    private void OnExpandClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is SeriesRow row) vm.ToggleSeriesExpandedCommand.Execute(row.Item);
        e.Handled = true;
    }

    /// <summary>A series row opens that series in the active pane, closes the dropdown and gives the pane focus.</summary>
    private void OnSeriesRowTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Avalonia.Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null) return;   // the chevron
        if (Vm is not { } vm || (sender as Control)?.DataContext is not SeriesRow row) return;
        vm.OpenInPane(row.Item);
        Flyout.Hide();
        this.FindAncestorOfType<DicomViewerView>()?.FocusActivePane();
    }

    /// <summary>A slice row shows that slice in the active pane; the dropdown stays open.</summary>
    private void OnSliceRowTapped(object? sender, TappedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is SliceRow row) vm.OpenSliceCommand.Execute(row);
    }

    private sealed class PairsEqualConverter : IMultiValueConverter
    {
        public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values.Count == 0 || values.Count % 2 != 0) return false;
            for (var i = 0; i < values.Count; i += 2)
                if (values[i] is null || !Equals(values[i], values[i + 1])) return false;
            return true;
        }
    }
}
