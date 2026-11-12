using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The left column of the Report Templates page: the Templates section, the Versions section of the selected template and the
/// comparison of two versions. The actions are in the page ribbon. Its data context is a <c>TemplateListViewModel</c>.
/// </summary>
public partial class TemplateListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public TemplateListPane()
    {
        InitializeComponent();
    }
}
