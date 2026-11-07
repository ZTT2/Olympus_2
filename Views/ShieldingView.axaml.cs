using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingView : UserControl
{
    public ShieldingView()
    {
        InitializeComponent();

        // Double-clicking a design opens it, the same as the "View" button.
        DesignGrid.DoubleTapped += (_, _) =>
        {
            if (DataContext is ShieldingViewModel vm && vm.ViewDesignCommand.CanExecute(null))
                vm.ViewDesignCommand.Execute(null);
        };
    }

    /// <summary>Double-clicking a verification opens it.</summary>
    private void OnVerificationDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is ShieldingViewModel vm && vm.OpenVerificationCommand.CanExecute(null))
            vm.OpenVerificationCommand.Execute(null);
    }
}
