using Avalonia.Controls;

namespace Olympus_2.Views.Designer;

/// <summary>The Releases tab of the Test Suites page.</summary>
public partial class ReleasesPane : UserControl
{
    /// <summary>
    /// Below this pane width (logical px) the selected release goes under the list instead of beside it: side by side, its two pickers
    /// per suite (suite version, report template) were too narrow to read on a small screen at the minimum UI scale.
    /// </summary>
    internal const double StackBelowWidth = 1500;

    private bool? _stacked;

    /// <summary>Creates the pane.</summary>
    public ReleasesPane()
    {
        InitializeComponent();
    }

    /// <summary>True for a pane width that puts the selected release under the list.</summary>
    internal static bool IsStackedWidth(double width) => width > 0 && width < StackBelowWidth;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange(IsStackedWidth(e.NewSize.Width));
    }

    private void Arrange(bool stacked)
    {
        if (_stacked == stacked) return;
        _stacked = stacked;
        ReleasesLayout.ColumnDefinitions = ColumnDefinitions.Parse(stacked ? "*" : "2*,3*");
        ReleasesLayout.RowDefinitions = RowDefinitions.Parse(stacked ? "Auto,Auto" : "Auto");
        Grid.SetColumn(ReleaseDetails, stacked ? 0 : 1);
        Grid.SetRow(ReleaseDetails, stacked ? 1 : 0);
    }
}
