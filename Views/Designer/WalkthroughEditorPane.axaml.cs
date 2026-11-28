using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The Walkthrough tab of the Edit Test screen: the Overview sub-tab (purpose, equipment, notes, manufacturer notes) and the Steps
/// sub-tab (<see cref="WalkthroughStepsPanel"/>, which owns drag to reorder, Alt+Up and Alt+Down, pictures and the drop of picture files).
/// </summary>
public partial class WalkthroughEditorPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public WalkthroughEditorPane()
    {
        InitializeComponent();
    }
}
