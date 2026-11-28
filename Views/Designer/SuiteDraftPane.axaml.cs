using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The Tests and Outline screen: header with the problem badges and Open Problems, a ribbon, and two tabs: Arrange Outline (the outline beside a side column that shows the selected test, or the suite header editor while no test is selected) and Find Tests. The test editor is hosted by the Edit Test screen.</summary>
public partial class SuiteDraftPane : UserControl
{
    /// <summary>Creates the editor pane.</summary>
    public SuiteDraftPane()
    {
        InitializeComponent();
    }
}
