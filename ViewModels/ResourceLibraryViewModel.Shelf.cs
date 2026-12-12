using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;

namespace Olympus_2.ViewModels;

/// <summary>A document on the Library shelf (RES.01): pinned or recently read, opened with a click.</summary>
public sealed record LibraryShelfEntry(string Title, string Subtitle, bool IsPinned, IRelayCommand Open);

/// <summary>One tile of the Library health strip (RES.15): a check, how many entries fail it, and the filter it turns on.</summary>
public sealed record LibraryHealthTile(LibraryHealthCheck Check, int Count, bool IsOn, IRelayCommand Toggle)
{
    public string Label => LibraryHealth.Label(Check);
    public string Tip => LibraryHealth.Tip(Check);
    public string CountText => Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public string Tone => Count == 0 ? StatusBadgeCell.Ok : Check == LibraryHealthCheck.MissingFiles ? StatusBadgeCell.Bad : StatusBadgeCell.Warn;
}

/// <summary>
/// The Library shelf (RES.01: pinned and recent documents above the overview) and health strip (RES.15: Needs specs, No units,
/// Missing files, Review due; a tile shows only the failing entries of the tab).
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasShelf))]
    private IReadOnlyList<LibraryShelfEntry> _shelf = Array.Empty<LibraryShelfEntry>();

    public bool HasShelf => Shelf.Count > 0;

    [ObservableProperty] private IReadOnlyList<LibraryHealthTile> _healthTiles = Array.Empty<LibraryHealthTile>();

    /// <summary>The health check whose failing entries the overview shows only (Needs specs uses <see cref="NeedsSpecs"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelFilter))]
    private LibraryHealthCheck? _healthFilter;

    partial void OnHealthFilterChanged(LibraryHealthCheck? value)
    {
        if (_buildingFilters) return;
        RefreshAfterFilter();
    }

    private bool PassesHealth(ReferenceModel model) => HealthFilter is not { } check || !LibraryHealth.IsModelCheck(check) ||
                                                       LibraryHealth.Fails(check, model, _page.Usage.CountOf, ModelSpecStatus.NeedsSpecs);

    /// <summary>A document check on: only the failing documents show; a model check on: no document shows.</summary>
    private bool PassesHealth(ResourceItem document) => HealthFilter is not { } check ||
                                                        (!LibraryHealth.IsModelCheck(check) && LibraryHealth.Fails(check, document, DateTime.Today));

    /// <summary>Builds the shelf from the signed-in account's pins and recent reads, and the tab's health tiles.</summary>
    private void RebuildShelfAndHealth()
    {
        var userId = GlobalConfig.currentUser?.UserId;
        var all = _page.Tabs.SelectMany(t => t.Resources.Select(r => (Tab: t, Item: r))).ToList();
        var documents = all.Select(x => x.Item).ToList();
        List<int> pinned, recent;
        try
        {
            pinned = DocumentShelf.Pinned(userId);
            recent = DocumentShelf.Recent(userId);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Could not read the Library shelf", e);
            pinned = recent = new List<int>();
        }

        LibraryShelfEntry EntryOf(ResourceItem item, bool isPinned)
        {
            var tab = all.First(x => ReferenceEquals(x.Item, item)).Tab;
            return new LibraryShelfEntry(TitleOf(item), tab.Name, isPinned, new RelayCommand(() => OpenEntry(tab, item)));
        }

        Shelf = DocumentShelf.Resolve(pinned, documents).Select(d => EntryOf(d, true))
            .Concat(DocumentShelf.Resolve(recent.Where(id => !pinned.Contains(id)), documents).Select(d => EntryOf(d, false)))
            .ToList();

        if (Tab is not { } shown)
        {
            HealthTiles = Array.Empty<LibraryHealthTile>();
            return;
        }
        var counts = LibraryHealth.Count(shown.Models.Where(m => PassesSiteFilter(m) && PassesMakeFilter(shown, m)), shown.Resources,
            _page.Usage.CountOf, ModelSpecStatus.NeedsSpecs, DateTime.Today);
        HealthTiles = counts
            .Where(kv => shown.IsGeneral ? !LibraryHealth.IsModelCheck(kv.Key) : true)
            .Select(kv => new LibraryHealthTile(kv.Key, kv.Value,
                kv.Key == LibraryHealthCheck.NeedsSpecs ? NeedsSpecs : HealthFilter == kv.Key,
                new RelayCommand(() => ToggleHealth(kv.Key))))
            .ToList();
    }

    /// <summary>After a read: the shelf's Recent list changed.</summary>
    internal void RefreshShelf() => RebuildShelfAndHealth();

    private void ToggleHealth(LibraryHealthCheck check)
    {
        if (check == LibraryHealthCheck.NeedsSpecs)
        {
            HealthFilter = null;
            NeedsSpecs = !NeedsSpecs;
            return;
        }
        NeedsSpecs = false;
        HealthFilter = HealthFilter == check ? null : check;
    }

    /// <summary>Pins or unpins the open document (the reading view's Pin action).</summary>
    [RelayCommand]
    private void TogglePin()
    {
        if (Article?.Item is not ResourceItem document) return;
        if (WriteOrError(() => DocumentShelf.TogglePin(document), "Could not change the pin.") is not null) return;
        RebuildShelfAndHealth();
        OnPropertyChanged(nameof(IsArticlePinned));
        OnPropertyChanged(nameof(PinText));
    }

    public bool IsArticlePinned => Article?.Item is ResourceItem document && DocumentShelf.IsPinned(GlobalConfig.currentUser?.UserId, document.Id);

    public string PinText => IsArticlePinned ? "Unpin" : "Pin to Shelf";
}
