using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The content of the Site Map window. The keys start on the map, and come back to it when placing mode begins or ends.</summary>
public partial class SiteMapView : UserControl
{
    private SiteMapViewModel? _model;

    public SiteMapView()
    {
        InitializeComponent();
        Placing.AddHandler(LostFocusEvent, (_, _) => _model?.ShowMarker(), RoutingStrategies.Bubble);
        Placing.AddHandler(KeyDownEvent, OnPlacingKeyDown, RoutingStrategies.Bubble);
        DataContextChanged += (_, _) => Follow(DataContext as SiteMapViewModel);
    }

    private void Follow(SiteMapViewModel? model)
    {
        if (_model is not null) _model.PropertyChanged -= OnModelChanged;
        _model = model;
        if (model is not null) model.PropertyChanged += OnModelChanged;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Map.FocusMap();
    }

    /// <summary>A click on the name ticks the site, like a click on its check box.</summary>
    private void OnRouteNameTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is RouteSiteChoice choice) choice.IsPicked = !choice.IsPicked;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The button that was clicked may be gone (its row, or the banner): the keys go to the map.
        if (e.PropertyName == nameof(SiteMapViewModel.IsPlacing)) Dispatcher.UIThread.Post(Map.FocusMap);
    }

    /// <summary>Enter in the Latitude or Longitude field shows the place typed there.</summary>
    private void OnPlacingKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Source is not TextBox) return;
        _model?.ShowMarker();
        e.Handled = true;
    }
}
