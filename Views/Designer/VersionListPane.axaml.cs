using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>
/// The version list of the selected test suite or report template, with its actions. Its data context is any
/// <see cref="Olympus_2.ViewModels.VersionListViewModel"/>. It owns no dialogs: the Test Suites page supplies the file pickers.
/// </summary>
public partial class VersionListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public VersionListPane()
    {
        InitializeComponent();
    }
}
