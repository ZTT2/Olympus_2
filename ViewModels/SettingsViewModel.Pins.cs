using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A pinned site or unit in Settings › Start page (SET-08): move it up or down, or unpin it.</summary>
public sealed partial class PinnedPlaceRow(ShellPlace place, SettingsViewModel owner)
{
    public ShellPlace Place { get; } = place;
    public string Title => Place.Title;
    public string Subtitle => Place.Subtitle;

    /// <summary>"Site", "Unit" or "Test".</summary>
    public string KindText => Place.Kind;

    [RelayCommand]
    private void MoveUp() => owner.MovePin(this, -1);

    [RelayCommand]
    private void MoveDown() => owner.MovePin(this, +1);

    [RelayCommand]
    private void Unpin() => owner.UnpinPlace(this);
}

/// <summary>
/// Settings › Start page, Pinned in the sidebar (SET-08): the pins the sidebar's site switcher shows (SHL-01), from the same
/// <see cref="ShellPlacesStore"/>, in pin order. Reorder and unpin apply at once with Undo; the switcher shows them on the next page.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>Where the pins are kept (tests use their own).</summary>
    internal ShellPlacesStore PlacesStore { get; set; } = ShellPlacesStore.Default;

    public ObservableCollection<PinnedPlaceRow> Pins { get; } = new();

    public bool HasPins => Pins.Count > 0;

    /// <summary>Show site groups first in the Site Workspace's lists of sites: the same choice as the box there, for the account. The page reads it when it opens.</summary>
    public bool SiteGroupsFirst
    {
        get => SiteWorkspaceViewStore.LoadSiteGroupsFirst();
        set
        {
            SiteWorkspaceViewStore.SaveSiteGroupsFirst(value);
            OnPropertyChanged();
        }
    }

    /// <summary>The box shows once there is a site group.</summary>
    public bool HasSiteGroups { get; } = Models.HealthSystems.All().Count > 0;

    private void LoadPins()
    {
        Pins.Clear();
        if (GlobalConfig.currentUser is { UserId: { } id })
            foreach (var place in PlacesStore.Load(id).Pinned) Pins.Add(new PinnedPlaceRow(place, this));
        OnPropertyChanged(nameof(HasPins));
    }

    /// <summary>Moves a pin one place up (-1) or down (+1).</summary>
    internal void MovePin(PinnedPlaceRow row, int step)
    {
        var order = Pins.Select(p => p.Place).ToList();
        var at = order.FindIndex(p => p.IsSameAs(row.Place));
        var to = at + step;
        if (at < 0 || to < 0 || to >= order.Count) return;
        var after = order.ToList();
        (after[at], after[to]) = (after[to], after[at]);
        ChangePins($"{row.Title} moved {(step < 0 ? "up" : "down")}", order, after);
    }

    internal void UnpinPlace(PinnedPlaceRow row)
    {
        var order = Pins.Select(p => p.Place).ToList();
        ChangePins($"{row.Title} unpinned", order, order.Where(p => !p.IsSameAs(row.Place)).ToList());
    }

    private void ChangePins(string message, List<ShellPlace> before, List<ShellPlace> after)
    {
        if (GlobalConfig.currentUser is not { UserId: { } id }) return;
        DoWithUndo("Settings", message, () => SavePins(id, after), () => SavePins(id, before), static () => { }, "The pins could not be saved.");
    }

    private void SavePins(int userId, List<ShellPlace> pins)
    {
        var state = PlacesStore.Load(userId);
        state.Pinned = pins.ToList();
        if (!PlacesStore.Save(userId, state)) throw new System.IO.IOException("The pins could not be saved.");
        LoadPins();
    }
}
