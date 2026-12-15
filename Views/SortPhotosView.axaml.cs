using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Sort Photos dialog (Q19); photos dropped anywhere on it are added.</summary>
public partial class SortPhotosView : UserControl
{
    public SortPhotosView()
    {
        InitializeComponent();
        PhotoDrop.Attach(this, () => DataContext is SortPhotosViewModel { CanAddPhotos: true }, paths => _ = (DataContext as SortPhotosViewModel)?.AddAsync(paths));
    }
}
