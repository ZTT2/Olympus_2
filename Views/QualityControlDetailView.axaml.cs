using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The QC page's selected check. Beside the grid (<see cref="IsWide"/> false) it is one scrolling column: the unit,
/// today's value and Record, the facts, the trend and the history. In the single-unit view (true) it uses the page's
/// width: record and facts | the large trend | the history. Both scroll vertically when the window is short.
/// </summary>
public partial class QualityControlDetailView : UserControl
{
    public static readonly StyledProperty<bool> IsWideProperty =
        AvaloniaProperty.Register<QualityControlDetailView, bool>(nameof(IsWide));

    public QualityControlDetailView()
    {
        InitializeComponent();
        ApplyLayout(wide: false);
    }

    /// <summary>Lay the detail out across the page (the single-unit view).</summary>
    public bool IsWide
    {
        get => GetValue(IsWideProperty);
        set => SetValue(IsWideProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsWideProperty) ApplyLayout(IsWide);
    }

    private void ApplyLayout(bool wide)
    {
        Classes.Set("Wide", wide);
        DetailBody.ColumnDefinitions = new ColumnDefinitions(wide ? "*,2*,2*" : "*");
        DetailBody.RowDefinitions = new RowDefinitions(wide ? "Auto,Auto" : "Auto,Auto,Auto,Auto,Auto");
        UnitLine.IsVisible = !wide;   // the single-unit view's header already names the unit
        Place(UnitLine, 0, 0, 1);
        Place(RecordArea, wide ? 0 : 1, 0, 1);
        Place(CheckDetails, wide ? 1 : 2, 0, 1);
        Place(TrendBox, wide ? 0 : 3, wide ? 1 : 0, wide ? 2 : 1);
        Place(HistorySection, wide ? 0 : 4, wide ? 2 : 0, wide ? 2 : 1);
    }

    private static void Place(Control control, int row, int column, int rowSpan)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetRowSpan(control, rowSpan);
    }
}
