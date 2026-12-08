using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Site Map dialog; tells the view model the map's size so it can fit the pins.</summary>
public partial class SiteMapView : UserControl
{
    public SiteMapView()
    {
        InitializeComponent();
        Map.SizeChanged += (_, e) => (DataContext as SiteMapViewModel)?.SetMapSize(e.NewSize.Width, e.NewSize.Height);
    }
}
