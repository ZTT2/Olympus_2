using System;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class TestEquipmentView : UserControl
{
    private TestEquipmentViewModel? _page;

    public TestEquipmentView()
    {
        InitializeComponent();
    }

    /// <summary>Enter on an instrument (Open, TEQ-03) moves the focus into the detail pane: its action bar, else its tabs.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.OpenRequested -= OnOpenRequested;
        _page = DataContext as TestEquipmentViewModel;
        if (_page is not null) _page.OpenRequested += OnOpenRequested;
    }

    private void OnOpenRequested(object? sender, EventArgs e) => DetailPane.FocusFirst();
}
