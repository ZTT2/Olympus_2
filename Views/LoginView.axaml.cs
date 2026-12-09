using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class LoginView : UserControl
{
    private LoginViewModel? _viewModel;

    public LoginView()
    {
        InitializeComponent();
        // Caps Lock is read when the password box gets the keyboard and after each key in it (SHL-07).
        PasswordBox.GotFocus += (_, _) => ReadCapsLock();
        PasswordBox.LostFocus += (_, _) =>
        {
            if (_viewModel is not null) _viewModel.IsCapsLockOn = false;
        };
        PasswordBox.AddHandler(KeyUpEvent, (_, _) => ReadCapsLock(), RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as LoginViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>The cursor starts in Password when the username was remembered, else in Username (SHL-07).</summary>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_viewModel is not { IsSigningIn: true } vm) return;
        Dispatcher.UIThread.Post(() => (vm.IsUsernameRemembered ? PasswordBox : UsernameBox).Focus(), DispatcherPriority.Input);
    }

    private void ReadCapsLock()
    {
        if (_viewModel is not null) _viewModel.IsCapsLockOn = OperatingSystem.IsWindows() && Console.CapsLock;
    }

    // When the "choose a new password" step appears, put the cursor in the first field.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.IsPasswordChangeRequired) && _viewModel?.IsPasswordChangeRequired == true)
            Dispatcher.UIThread.Post(() => NewPasswordBox.Focus(), DispatcherPriority.Input);
    }
}
