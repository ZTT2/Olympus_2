using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// The DICOM Viewer's import, in the side panel's Series tab only: the Primary "Import…" runs the page's
/// <c>ImportFilesCommand</c>; its "⋯" menu holds "Import files or a ZIP…" (<c>ImportFilesCommand</c>) and
/// "Import a folder…" (<c>ImportFolderCommand</c>).
/// </summary>
public partial class ViewerImportButtons : UserControl
{
    public ViewerImportButtons() => InitializeComponent();
}
