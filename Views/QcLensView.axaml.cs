using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The QC page's cross-site list (QC-01): a double-click on a unit row opens it like Enter does.</summary>
public partial class QcLensView : UserControl
{
    public QcLensView()
    {
        InitializeComponent();
    }

    private void OnUnitsDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is QcLensViewModel lens && lens.OpenCommand.CanExecute(null)) lens.OpenCommand.Execute(null);
    }
}
