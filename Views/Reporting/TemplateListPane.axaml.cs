using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The Templates pane of the Report Templates page: the test report templates with New, New Draft and Delete Template, and below
/// them the shared <see cref="VersionListPane"/> for the selected template's versions. Its data context is a <c>TemplateListViewModel</c>.
/// </summary>
public partial class TemplateListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public TemplateListPane()
    {
        InitializeComponent();
    }
}
