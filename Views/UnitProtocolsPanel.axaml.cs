using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The Protocols tab. Below <see cref="NarrowWidth"/> the selected protocol's pane drops below the explorer instead of
/// squeezing beside it, so nothing has to scroll sideways.
/// </summary>
public partial class UnitProtocolsPanel : UserControl
{
    internal const double NarrowWidth = 1180;

    public UnitProtocolsPanel()
    {
        InitializeComponent();
        Body.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty) Arrange(Body.Bounds.Width);
        };
    }

    private bool? _narrow;

    private void Arrange(double width)
    {
        var narrow = width > 0 && width < NarrowWidth;
        if (narrow == _narrow) return;
        _narrow = narrow;
        Grid.SetRow(Pane, narrow ? 1 : 0);
        Grid.SetColumn(Pane, narrow ? 1 : 2);
        Grid.SetColumnSpan(Pane, narrow ? 2 : 1);
        Body.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1.5, GridUnitType.Star);
        Body.RowDefinitions[1].Height = narrow ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }
}
