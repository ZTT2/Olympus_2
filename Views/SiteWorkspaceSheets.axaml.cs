using System;
using System.ComponentModel;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Site Workspace's side sheets (SWS-01). The record sheet's ⋯ menu is filled here from the open editor's actions (Delete
/// Contact…, Delete Document…), since they change with each record.
/// </summary>
public partial class SiteWorkspaceSheets : UserControl
{
    private SiteWorkspaceViewModel? _page;

    public SiteWorkspaceSheets()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.Sheet.PropertyChanged -= OnSheetChanged;
        _page = DataContext as SiteWorkspaceViewModel;
        if (_page is not null) _page.Sheet.PropertyChanged += OnSheetChanged;
        FillMenu();
    }

    private void OnSheetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SideSheetState<WorkspaceSheet>.Editor)) FillMenu();
    }

    private void FillMenu()
    {
        RecordSheet.MenuItems.Clear();
        if (_page?.Sheet.Editor is not { } sheet) return;
        foreach (var action in sheet.MenuActions)
        {
            var item = new MenuItem { Header = action.Label, Command = action.Command };
            item.Classes.Add("Destructive");
            RecordSheet.MenuItems.Add(item);
        }
    }
}
