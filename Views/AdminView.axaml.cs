using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class AdminView : UserControl
{
    public AdminView()
    {
        InitializeComponent();
    }

    // Double-clicking an account opens it in the side sheet, as Enter does.
    private void OnAccountDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is AdminViewModel { SelectedUser: { } user } admin && admin.EditUserCommand.CanExecute(user))
            admin.EditUserCommand.Execute(user);
    }
}
