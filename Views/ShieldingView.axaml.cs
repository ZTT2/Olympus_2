using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingView : UserControl
{
    public ShieldingView()
    {
        InitializeComponent();
    }

    /// <summary>A double-click on a design row opens it in the editor (a site heading only expands).</summary>
    private void OnDesignsDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ShieldingViewModel { Lens.SelectedRow: not null } page && page.Lens.OpenCommand.CanExecute(null))
            page.Lens.OpenCommand.Execute(null);
    }

    /// <summary>A double-click on a verification row opens it.</summary>
    private void OnVerificationsDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is ShieldingViewModel { Lens.SelectedVerification: not null } page && page.Lens.OpenVerificationCommand.CanExecute(null))
            page.Lens.OpenVerificationCommand.Execute(null);
    }
}
