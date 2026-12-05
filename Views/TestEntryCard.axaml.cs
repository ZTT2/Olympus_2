using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The test card of the testing dialog: one test's header, readings, result, limits and notes.
/// The live preview in the test designer draws the same control. In a narrow place (the Preview pane of Tests and Outline) the
/// row stacks: the name on its own line, then the reading, the limit and the result, then the actions, so nothing overlaps.
/// </summary>
public partial class TestEntryCard : UserControl
{
    /// <summary>Below this width the card's row stacks (the five columns no longer fit beside a readable name).</summary>
    private const double StackBelowWidth = 640;

    private bool _stacked;

    public TestEntryCard()
    {
        InitializeComponent();
        CardRow.SizeChanged += (_, e) => Arrange(e.NewSize.Width < StackBelowWidth);
    }

    /// <summary>True while the row is stacked (for tests).</summary>
    public bool IsStacked => _stacked;

    private void Arrange(bool stacked)
    {
        if (stacked == _stacked) return;
        _stacked = stacked;
        CardRow.RowSpacing = stacked ? CardRow.ColumnSpacing : 0;
        if (stacked)
        {
            // One column: name; reading, limit and result side by side under it; then the actions.
            CardRow.ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*");
            CardRow.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
            Place(RowName, 0, 0, 3);
            Place(RowReading, 1, 0, 1);
            Place(RowLimits, 1, 1, 1);
            Place(RowResult, 1, 2, 1);
            Place(RowActions, 2, 0, 3);
        }
        else
        {
            CardRow.RowDefinitions = new RowDefinitions();
            CardRow.ColumnDefinitions = new ColumnDefinitions
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "TestReading" },
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "TestLimit" },
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "TestResult" },
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "TestActions" }
            };
            Place(RowName, 0, 0, 1);
            Place(RowReading, 0, 1, 1);
            Place(RowLimits, 0, 2, 1);
            Place(RowResult, 0, 3, 1);
            Place(RowActions, 0, 4, 1);
        }
    }

    private static void Place(Control control, int row, int column, int span)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, span);
    }
}
