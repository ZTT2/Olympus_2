using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// A page group: a sidebar header (Physics Testing, Radiation Safety, Physics Tools) that opens and closes to
/// show the pages under it. Not a page itself; clicking the header only opens or closes the group. The group
/// opens by itself when one of its pages becomes the current page, however it was reached (sidebar, Ctrl+K
/// search, start page). Open groups are remembered for the current sign-in only.
/// </summary>
public sealed partial class SidebarPageGroup : ObservableObject
{
    public SidebarPageGroup(string title, LucideIconKind icon, params ApplicationPageNames[] pages)
    {
        Title = title;
        Icon = icon;
        Pages = pages;
    }

    /// <summary>The header text.</summary>
    public string Title { get; }

    public LucideIconKind Icon { get; }

    /// <summary>The pages under the header, in sidebar order.</summary>
    public IReadOnlyList<ApplicationPageNames> Pages { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChevronIcon))]
    private bool _isExpanded;

    /// <summary>True when the current page is one of this group's pages.</summary>
    [ObservableProperty] private bool _containsCurrentPage;

    /// <summary>
    /// The header is highlighted when the group is closed and holds the current page, so the sidebar always shows
    /// where you are. An open group highlights the page itself instead.
    /// </summary>
    public bool IsHighlighted => ContainsCurrentPage && !IsExpanded;

    public LucideIconKind ChevronIcon => IsExpanded ? LucideIconKind.ChevronDown : LucideIconKind.ChevronRight;

    public bool Contains(ApplicationPageNames page) => Pages.Contains(page);

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    /// <summary>Called by <see cref="HomeViewModel"/> whenever the current page changes.</summary>
    public void ShowCurrentPage(ApplicationPageNames? page)
    {
        ContainsCurrentPage = page is { } p && Contains(p);
        if (ContainsCurrentPage) IsExpanded = true;
    }

    // The header is a radio-style sidebar item: clicking it checks it on screen. Raising IsHighlighted after every
    // change makes its one-way IsChecked binding put the real highlight back, whether or not the value changed.
    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(IsHighlighted));
    partial void OnContainsCurrentPageChanged(bool value) => OnPropertyChanged(nameof(IsHighlighted));
}
