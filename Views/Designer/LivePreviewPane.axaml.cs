using System;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The live preview of the test designer: the test card with sample readings, the other results and the unit attributes.</summary>
public partial class LivePreviewPane : UserControl
{
    /// <summary>Puts the unit attributes under the test result instead of beside it (for the narrow Preview pane of Tests and Outline).</summary>
    public static readonly StyledProperty<bool> IsStackedProperty = AvaloniaProperty.Register<LivePreviewPane, bool>(nameof(IsStacked));

    /// <summary>True when the two sections are stacked.</summary>
    public bool IsStacked
    {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsStackedProperty) PlaceSections();
    }

    private void PlaceSections()
    {
        Sections.ColumnDefinitions = IsStacked ? new ColumnDefinitions("*") : new ColumnDefinitions("3*,2*");
        Sections.RowDefinitions = IsStacked ? new RowDefinitions("Auto,Auto") : new RowDefinitions();
        Grid.SetColumn(UnitSection, IsStacked ? 0 : 1);
        Grid.SetRow(UnitSection, IsStacked ? 1 : 0);
    }

    /// <summary>Creates the pane.</summary>
    public LivePreviewPane()
    {
        InitializeComponent();
        ShowWhenThereIsAPreview();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ShowWhenThereIsAPreview();
    }

    // Without a view model the pane draws nothing at all, not its headings.
    private void ShowWhenThereIsAPreview()
    {
        if (Content is Control root) root.IsVisible = DataContext is not null;
    }
}
