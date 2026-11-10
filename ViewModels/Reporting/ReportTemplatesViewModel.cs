namespace Olympus_2.ViewModels;

/// <summary>
/// The Report Templates page (administrators only): the report designer for test report templates. This is the empty
/// page; its panes (Templates, Canvas, Palette, Properties, Preview) are added in later tasks.
/// </summary>
public partial class ReportTemplatesViewModel : PageViewModel
{
    /// <summary>The page title.</summary>
    public string Title => "Report Templates";
}
