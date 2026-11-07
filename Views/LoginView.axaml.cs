using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class LoginView : UserControl
{
    private LoginViewModel? _viewModel;

    public LoginView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as LoginViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    // When the "choose a new password" step appears, put the cursor in the first field.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoginViewModel.IsPasswordChangeRequired) && _viewModel?.IsPasswordChangeRequired == true)
            Dispatcher.UIThread.Post(() => NewPasswordBox.Focus(), DispatcherPriority.Input);
    }
}
