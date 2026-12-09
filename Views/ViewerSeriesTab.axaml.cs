using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The side panel's Series tab: the series list (Enter or double-click opens a series, Delete takes it off the list, or drag it onto a pane), import progress and skipped files.</summary>
public partial class ViewerSeriesTab : UserControl
{
    /// <summary>The left press on a series row, kept until the pointer moves past the drag threshold (or is released).</summary>
    private PointerPressedEventArgs? _seriesPress;
    private Point _seriesPressAt;
    private ImportedSeriesItem? _seriesPressItem;

    public ViewerSeriesTab()
    {
        InitializeComponent();
        SeriesList.AddHandler(PointerPressedEvent, OnSeriesPointerPressed, RoutingStrategies.Tunnel);
        SeriesList.AddHandler(PointerMovedEvent, OnSeriesPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeriesList.AddHandler(PointerReleasedEvent, OnSeriesPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeriesList.AddHandler(InputElement.PointerCaptureLostEvent, OnSeriesPointerEnded, RoutingStrategies.Direct);
    }

    private DicomViewerViewModel? Vm => DataContext as DicomViewerViewModel;

    /// <summary>
    /// A left press on a series row is remembered but not handled, so selection and double-click work as before. Once
    /// the pointer has moved past <see cref="DragThreshold"/>, the row starts a series drag onto a pane.
    /// </summary>
    private void OnSeriesPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearSeriesPress();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is not ImportedSeriesItem item) return;
        _seriesPress = e;
        _seriesPressAt = e.GetPosition(this);
        _seriesPressItem = item;
    }

    private async void OnSeriesPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_seriesPress is not { } press || _seriesPressItem is not { } item) return;
        if (!DragThreshold.Exceeded(_seriesPressAt, e.GetPosition(this))) return;
        ClearSeriesPress();
        await DragStart.RunAsync(press, SeriesDrag.Create(item), DragDropEffects.Copy);
    }

    private void OnSeriesPointerEnded(object? sender, RoutedEventArgs e) => ClearSeriesPress();

    private void ClearSeriesPress()
    {
        _seriesPress = null;
        _seriesPressItem = null;
    }

    private void OnSeriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.SelectedSeries is { } item) Vm.OpenInPane(item);
    }

    /// <summary>The list's keys (S3, DCM-08): Enter opens the selected series in the active pane, Delete takes it off the list.</summary>
    private void OnSeriesListKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { SelectedSeries: { } item } vm || e.KeyModifiers != KeyModifiers.None) return;
        if (KeyMap.Open.Matches(e.Key, e.KeyModifiers)) vm.OpenInPane(item);
        else if (KeyMap.Delete.Matches(e.Key, e.KeyModifiers)) vm.RemoveSeriesCommand.Execute(item);
        else return;
        e.Handled = true;
    }
}
