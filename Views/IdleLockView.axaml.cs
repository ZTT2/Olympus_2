using System;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The idle lock screen (D226). When it appears, the cursor goes to the password box; Enter unlocks.</summary>
public partial class IdleLockView : UserControl
{
    private IdleLockViewModel? _viewModel;

    public IdleLockView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.Shown -= OnShown;
        _viewModel = DataContext as IdleLockViewModel;
        if (_viewModel is not null) _viewModel.Shown += OnShown;
    }

    private void OnShown(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => PasswordBox.Focus(), DispatcherPriority.Input);
}
