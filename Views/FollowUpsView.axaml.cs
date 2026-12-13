using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Follow-ups page (wave 3 lens): keeps the page's list of selected rows current (several rows: the bulk-action bar), and opens
/// the row in the Site Workspace on a double-click or Ctrl+Enter (Enter is the list's Open key).
/// </summary>
public partial class FollowUpsView : UserControl
{
    public FollowUpsView()
    {
        InitializeComponent();
        // The flyouts close once a name is picked, Assign is pressed or the follow-up is resolved (a flyout stays open by itself).
        BulkAssign.AddHandler(Button.ClickEvent, (_, e) => CloseFlyout(BulkAssign, e), RoutingStrategies.Bubble);
        ResolveButton.AddHandler(Button.ClickEvent, (_, e) => CloseFlyout(ResolveButton, e), RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnPageKeyDown, RoutingStrategies.Tunnel);
    }

    private static void CloseFlyout(Button owner, RoutedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, owner)) owner.Flyout?.Hide();
    }

    private FollowUpsViewModel? Page => DataContext as FollowUpsViewModel;

    private void OnListSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        Page?.SetSelectedRows(FollowUpList.SelectedItems?.OfType<IssueRow>() ?? Enumerable.Empty<IssueRow>());

    /// <summary>Ctrl+Enter (KeyMap.OpenInHubOrConfirm) on the list: the row in the Site Workspace. In the sheet the sheet takes it.</summary>
    private void OnPageKeyDown(object? sender, KeyEventArgs e)
    {
        if (Page is { IsReviewing: true } reviewing)
        {
            OnReviewKeyDown(reviewing, e);
            return;
        }

        if (!KeyMap.OpenInHubOrConfirm.Matches(e.Key, e.KeyModifiers) || Page is not { } page) return;
        if (e.Source is Control source && source.FindAncestorOfType<Olympus_2.Controls.SideSheet>() is not null) return;
        page.OpenInSiteWorkspaceCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// Review meeting keys (FUP.10): Esc ends it; outside a text box the arrows move and T, A, R are Mark Told, Assign (to the name typed,
    /// or into the Responsible box when it is empty) and Resolve.
    /// </summary>
    private void OnReviewKeyDown(FollowUpsViewModel page, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            page.EndReviewCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Source is TextBox || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Left: page.ReviewPreviousCommand.Execute(null); break;
            case Key.Right: page.ReviewNextCommand.Execute(null); break;
            case Key.T: page.ReviewMarkToldCommand.Execute(null); break;
            case Key.A when string.IsNullOrWhiteSpace(page.Responsible): ReviewResponsibleBox.Focus(); break;
            case Key.A: page.ReviewAssignCommand.Execute(null); break;
            case Key.R when string.IsNullOrWhiteSpace(page.Resolution): ReviewResolutionBox.Focus(); break;
            case Key.R: page.ReviewResolveCommand.Execute(null); break;
            default: return;
        }

        e.Handled = true;
    }
}
