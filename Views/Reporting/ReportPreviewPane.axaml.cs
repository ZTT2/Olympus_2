using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The preview pane of the report designer: the test session picker, the Client Copy tick, Refresh Preview and the rendered report page by page.
/// All behaviour is in <c>ReportPreviewViewModel</c>.
/// </summary>
public partial class ReportPreviewPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public ReportPreviewPane()
    {
        InitializeComponent();
    }
}
