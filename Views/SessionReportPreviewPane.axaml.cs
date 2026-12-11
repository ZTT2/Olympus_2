using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The testing dialog's report preview pane: the pages of the report of what is entered now, as wide as the pane times the zoom
/// (item 22: Zoom In, Zoom Out, Fit Width; Ctrl+wheel over the pages).
/// </summary>
public partial class SessionReportPreviewPane : UserControl
{
    private SessionReportPreviewViewModel? _viewModel;

    public SessionReportPreviewPane()
    {
        InitializeComponent();
        PagesScroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty) ApplyZoom();
        };
        PagesScroll.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel = DataContext as SessionReportPreviewViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelChanged;
        ApplyZoom();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(SessionReportPreviewViewModel.Zoom)) ApplyZoom();
    }

    /// <summary>The pages' width: the pane's width (less the gutter) times the zoom.</summary>
    private void ApplyZoom()
    {
        var viewport = PagesScroll.Viewport.Width;
        if (viewport <= 0 || double.IsInfinity(viewport)) return;
        var available = Math.Max(0, viewport - PagesList.Margin.Left - PagesList.Margin.Right);
        PagesList.Width = Math.Floor(available * (_viewModel?.Zoom ?? 1));
    }

    /// <summary>Ctrl+wheel over the pages zooms; the wheel alone scrolls.</summary>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_viewModel is not { } vm || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0) return;
        if (e.Delta.Y > 0) vm.ZoomInCommand.Execute(null);
        else vm.ZoomOutCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>Ctrl+= or Ctrl++ zooms in, Ctrl+- out, Ctrl+0 fits the width; true when the key was one of them (the testing dialog asks).</summary>
    internal static bool HandleZoomKey(SessionReportPreviewViewModel vm, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return false;
        var command = e.Key switch
        {
            Key.OemPlus or Key.Add => vm.ZoomInCommand,
            Key.OemMinus or Key.Subtract => vm.ZoomOutCommand,
            Key.D0 or Key.NumPad0 => vm.FitWidthCommand,
            _ => null
        };
        if (command is null) return false;
        if (command.CanExecute(null)) command.Execute(null);
        return true;
    }
}
