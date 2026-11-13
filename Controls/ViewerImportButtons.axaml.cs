using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// The DICOM Viewer's import buttons (Import files…, Import folder…), defined once for the ribbon's Series group and
/// the side panel's Series tab. Both run the page's <c>ImportFilesCommand</c> and <c>ImportFolderCommand</c>.
/// </summary>
public partial class ViewerImportButtons : UserControl
{
    public ViewerImportButtons() => InitializeComponent();
}
