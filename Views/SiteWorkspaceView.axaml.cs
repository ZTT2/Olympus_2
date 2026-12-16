using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Site Workspace page. Escape closes the details pane when no dialog, drop-down or text box has it.</summary>
public partial class SiteWorkspaceView : UserControl
{
    private TopLevel? _top;

    public SiteWorkspaceView()
    {
        InitializeComponent();
        WatchSiteGroups();
        RowList.SizeChanged += (_, e) => FitRows(e.NewSize.Width);
        DataContextChanged += (_, _) => FitRows(RowList.Bounds.Width);
        // Photos dropped while a past visit is open go to its Sort Photos (Q19); other files go on to the window.
        PhotoDrop.Attach(this, () => DataContext is SiteWorkspaceViewModel { SelectedVisitDay: not null },
            paths => (DataContext as SiteWorkspaceViewModel)?.DropVisitPhotos(paths));
    }

    /// <summary>The page puts the rows' buttons in a menu when the list is too narrow for them.</summary>
    private void FitRows(double width)
    {
        if (width > 0 && DataContext is SiteWorkspaceViewModel page) page.ListWidth = width;
    }

    // Heard on the window, as on the QC page: the focus can be anywhere, and the shell marks Escape handled on its way up.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && HubKey(e)) return;
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        if (!IsEffectivelyVisible || DataContext is not SiteWorkspaceViewModel { HasDetail: true, IsSheetOpen: false, IsHostingEditor: false } page) return;
        var source = e.Source as Visual;
        if (source is ComboBox { IsDropDownOpen: true } || source?.FindAncestorOfType<ComboBox>() is { IsDropDownOpen: true }) return;
        if (source is TextBox || source?.FindAncestorOfType<TextBox>() is not null) return;
        if (DialogLayer.IsDialogActive(source)) return;
        page.CloseDetailCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// The hub's keys (KeyMap, Site Workspace area): Ctrl+B folds the tree, Ctrl+T starts a test on a unit, Ctrl+Shift+V starts a
    /// visit on a site. Not while a dialog is open.
    /// </summary>
    private bool HubKey(KeyEventArgs e)
    {
        if (!IsEffectivelyVisible || DataContext is not SiteWorkspaceViewModel page) return false;
        if (DialogLayer.IsDialogActive(e.Source as Visual)) return false;
        var command = KeyMap.ToggleSitesTree.Matches(e.Key, e.KeyModifiers) ? page.ToggleSitesTreeCommand
            : KeyMap.StartTest.Matches(e.Key, e.KeyModifiers) && page.IsUnitRecord ? page.StartTestCommand
            : KeyMap.StartVisit.Matches(e.Key, e.KeyModifiers) && page is { HasRecord: true, IsUnitRecord: false } ? page.StartVisitCommand
            : null;
        if (command is null) return false;
        command.Execute(null);
        e.Handled = true;
        return true;
    }
}
