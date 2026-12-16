using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>Add or edit a health system (Q31).</summary>
public partial class HealthSystemEditorView : UserControl
{
    public HealthSystemEditorView()
    {
        InitializeComponent();
        PhotoDrop.Attach(this, () => DataContext is ViewModels.HealthSystemEditorViewModel, paths => _ = (DataContext as ViewModels.HealthSystemEditorViewModel)?.DropPictureAsync(paths[0]), takesFolders: false);
    }
}
