using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The draft suite version editor: toolbar, outline, the test editor (or the suite header editor while no test is selected) and the live problems list.</summary>
public partial class SuiteDraftPane : UserControl
{
    /// <summary>Creates the editor pane.</summary>
    public SuiteDraftPane()
    {
        InitializeComponent();
    }
}
