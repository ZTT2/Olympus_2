using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The keys of the lists of sites with Show site groups first: Enter opens the group of the focused line, Backspace and Alt+Left go one
/// level up. The focus stays in the list: a level replaces its lines.
/// </summary>
public partial class SiteWorkspaceView
{
    private SiteWorkspaceViewModel? _watched;
    private string _levelShown = string.Empty;

    private void WatchSiteGroups()
    {
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnLevelChanged;
            _watched = DataContext as SiteWorkspaceViewModel;
            if (_watched is not null) _watched.PropertyChanged += OnLevelChanged;
        };
        AddHandler(ContextRequestedEvent, (_, e) => SiteGroupMenu(e));
        AddHandler(KeyDownEvent, (_, e) => SiteGroupKeys(e), RoutingStrategies.Tunnel);   // before the list takes Enter for its selection
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if ((e.Source as Control)?.DataContext is SiteGroupCrumb or SiteGroupCard or WorkspaceNode { IsSiteGroup: true }) FocusList();
        });
    }

    /// <summary>The site group of a line of the tree, a button of the rail or a card; null for anything else, Ungrouped sites too.</summary>
    internal static string? GroupKeyOf(object? line) =>
        line switch { WorkspaceNode n => n.SiteGroupKey, SiteGroupCard c => c.Key, WorkspaceRailSite r => r.SiteGroupKey, _ => null } is { } key && key != SiteGroupLevel.UngroupedKey ? key : null;

    private void SiteGroupMenu(ContextRequestedEventArgs e)
    {
        if (e.Handled || e.Source is not Control source || GroupKeyOf(source.DataContext) is not { } key || BuildSiteGroupMenu(key) is not { } menu) return;
        menu.ShowAt(source, showAtPointer: e.TryGetPosition(source, out _));
        e.Handled = true;
    }

    /// <summary>The menu of a site group: Open, Set Picture… and, when it has one, Remove Picture.</summary>
    internal MenuFlyout? BuildSiteGroupMenu(string key)
    {
        if (DataContext is not SiteWorkspaceViewModel page) return null;
        MenuItem Item(string header, LucideIconKind icon, Action run)
        {
            var glyph = new LucideIcon { Kind = icon };
            glyph.Bind(LucideIcon.SizeProperty, glyph.GetResourceObservable("IconSizeSm"));
            var item = new MenuItem { Header = header, Icon = glyph };
            item.Click += (_, _) => run();
            return item;
        }

        var menu = new MenuFlyout();
        menu.Items.Add(Item("Open", LucideIconKind.FolderOpen, () => page.OpenLevel(key)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Set Picture…", LucideIconKind.ImagePlus, () => page.SetGroupPictureCommand.Execute(key)));
        if (SiteGroupImageCache.Has(key)) menu.Items.Add(Item("Remove Picture", LucideIconKind.ImageOff, () => page.RemoveGroupPictureCommand.Execute(key)));
        return menu;
    }

    /// <summary>A new level starts at its first line (or at the selected one, when that is further down), not where the level before was scrolled to.</summary>
    private void OnLevelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SiteWorkspaceViewModel.TreePath) || _watched is null) return;
        var level = string.Join('/', _watched.TreePath.Select(c => c.Name));
        if (level == _levelShown) return;   // the same level, read or folded again: it stays where it is
        _levelShown = level;
        // The list's own scroll to the selected line guesses the heights of the new lines and can push the first one out of reach above the
        // top, so it waits until the lines are laid out.
        TreeList.AutoScrollToSelectedItem = false;
        if (TreeList.Scroll is { } scroll) scroll.Offset = default;
        Dispatcher.UIThread.Post(() =>
        {
            TreeList.UpdateLayout();
            ShowLine(TreeList.SelectedIndex);
            TreeList.AutoScrollToSelectedItem = true;
        }, DispatcherPriority.Background);
    }

    /// <summary>Scrolls to a line of the tree only when it is not on screen in full.</summary>
    private void ShowLine(int index)
    {
        if (index < 0 || index >= TreeList.ItemCount) return;
        if (TreeList.ContainerFromIndex(index) is { } line && line.TranslatePoint(default, TreeList) is { Y: >= 0 } at && at.Y + line.Bounds.Height <= TreeList.Bounds.Height) return;
        TreeList.ScrollIntoView(index);
    }

    /// <summary>Alt+Left is for the list that has the focus, not for the shell's Back: there is a level to go up to.</summary>
    internal static bool TakesAltLeft(object? source) =>
        (source as Visual)?.FindAncestorOfType<SiteWorkspaceView>(includeSelf: true) is { } view && view.CanGoUpFrom(source as Visual);

    private bool CanGoUpFrom(Visual? source) =>
        DataContext is SiteWorkspaceViewModel { CanGoUpOneGroup: true } && source is not null && source is not TextBox && source.FindAncestorOfType<TextBox>() is null
        && (TreeList.IsVisualAncestorOf(source) || TreePathBar.IsVisualAncestorOf(source) || ReferenceEquals(source, TreeList) || SiteCardsPicker.IsVisualAncestorOf(source));

    private void SiteGroupKeys(KeyEventArgs e)
    {
        if (DataContext is not SiteWorkspaceViewModel page || !IsEffectivelyVisible) return;
        var source = e.Source as Visual;
        if (KeyMap.UpOneSiteGroup.Matches(e.Key, e.KeyModifiers) || KeyMap.GoBack.Matches(e.Key, e.KeyModifiers))
        {
            if (!CanGoUpFrom(source) || DialogLayer.IsDialogActive(source)) return;
            page.GoUpOneGroupCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && source is ListBoxItem { DataContext: WorkspaceNode { IsSiteGroup: true } group } && TreeList.IsVisualAncestorOf(source))
        {
            group.OpenCommand?.Execute(null);
        }
        else
        {
            return;
        }

        e.Handled = true;
        FocusList();
    }

    /// <summary>The line or card that had the focus is gone: the selected line, else the first one, takes it.</summary>
    private void FocusList() => Dispatcher.UIThread.Post(() =>
    {
        if (DataContext is SiteWorkspaceViewModel { IsSitePickerOpen: true })
        {
            SiteCardsPicker.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("SiteCard") && b.IsEffectivelyVisible)?.Focus();
            return;
        }

        var index = TreeList.SelectedIndex < 0 ? 0 : TreeList.SelectedIndex;
        if (index >= TreeList.ItemCount) return;
        TreeList.UpdateLayout();
        ShowLine(index);
        TreeList.ContainerFromIndex(index)?.Focus();
    }, DispatcherPriority.Background);
}
