using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

// The shielding layer (glossary: Shielding layer): each unit's shielding state on the floor map (No design, Draft, Approved · not
// verified, Verified pass or fail, as the Shielding page's Rooms view says), with the rooms of units that have a design hatched.
// No data of its own: designs belong to units. Read when the layer is turned on.
public sealed partial class FloorMapsViewModel
{
    /// <summary>A unit's newest shielding design and its state.</summary>
    public sealed record ShieldingMark(int? DesignId, string State, PinTone Tone);

    private Dictionary<int, ShieldingMark> _shielding = new();
    private Action<int?>? _openShielding;

    [ObservableProperty] private bool _showsShielding;

    /// <summary>Opens the site's Shielding tab at a design (null: the tab itself). Set by the Site Workspace.</summary>
    public void UseShieldingOpener(Action<int?> open) => _openShielding = open;

    partial void OnShowsShieldingChanged(bool value)
    {
        if (value) LoadShielding();
        else RaiseScene();
        OnPropertyChanged(nameof(SelectedShielding));
        OnPropertyChanged(nameof(HasSelectedShielding));
    }

    private void LoadShielding()
    {
        var ids = _units.Select(u => u.UnitId).ToHashSet();
        _ = Loading.Run("the site's shielding designs", () => ReadShielding(ids), marks =>
        {
            _shielding = marks;
            RaiseScene();
            OnPropertyChanged(nameof(SelectedShielding));
            OnPropertyChanged(nameof(HasSelectedShielding));
        });
    }

    /// <summary>The newest design of each unit and its state, for the given units.</summary>
    internal static Dictionary<int, ShieldingMark> ReadShielding(IReadOnlySet<int> unitIds)
    {
        var designs = ShieldingManager.GetAllDesigns().Where(d => d.DesignID is not null && d.UnitID is { } u && unitIds.Contains(u)).ToList();
        var ids = designs.Select(d => d.DesignID!.Value).ToHashSet();
        var verifications = ShieldingVerificationManager.GetAll().Where(v => ids.Contains(v.DesignId))
            .GroupBy(v => v.DesignId).ToDictionary(g => g.Key, g => (IReadOnlyList<ShieldingVerification>)g.OrderByDescending(v => v.Date).ToList());
        return designs.GroupBy(d => d.UnitID!.Value).ToDictionary(g => g.Key, g =>
        {
            var newest = g.OrderByDescending(d => d.ModifiedDate ?? d.CreatedDate).ThenByDescending(d => d.Revision ?? 0).First();
            var row = new ShieldingLensRow(newest, new Sites(), new Units(),
                verifications.TryGetValue(newest.DesignID!.Value, out var list) ? list : Array.Empty<ShieldingVerification>(), false);
            var pill = ShieldingLens.RoomState(row);
            return new ShieldingMark(newest.DesignID, pill.Text, ToneOf(pill.Tone));
        });
    }

    private static PinTone ToneOf(string badgeTone) => badgeTone switch
    {
        StatusBadgeCell.Ok => PinTone.Success,
        StatusBadgeCell.Warn => PinTone.Warning,
        StatusBadgeCell.Bad => PinTone.Error,
        _ => PinTone.Muted
    };

    /// <summary>A unit's mark in the shielding layer: its design's state, "No design" for a shielded modality, null otherwise.</summary>
    private ShieldingMark? ShieldingOf(MapUnit unit) =>
        _shielding.TryGetValue(unit.UnitId, out var mark) ? mark
        : ShieldingOptions.IsShielded(unit.Modality) ? new ShieldingMark(null, "No design", PinTone.Error) : null;

    private partial PinTone ToneFor(MapUnit unit) => ShowsShielding ? ShieldingOf(unit)?.Tone ?? PinTone.Muted : unit.Tone;

    private partial string LabelFor(MapUnit unit) =>
        ShowsShielding ? ShieldingOf(unit)?.State ?? "Not shielded" : FloorMapLayout.LabelOf(unit, _label);

    /// <summary>The rooms of units with a design are hatched (controlled areas).</summary>
    private partial bool IsHatched(MapUnit unit) => ShowsShielding && _shielding.ContainsKey(unit.UnitId);

    private bool IsDimmedByShielding(MapUnit unit) => ShowsShielding && ShieldingOf(unit) is null;

    public string? SelectedShielding => ShowsShielding && SelectedUnit is { } unit ? "Shielding: " + (ShieldingOf(unit)?.State ?? "not a shielded modality") : null;
    public bool HasSelectedShielding => SelectedShielding is not null && _openShielding is not null;

    [RelayCommand]
    private void OpenShielding()
    {
        if (SelectedUnit is not { } unit) return;
        _openShielding?.Invoke(ShieldingOf(unit)?.DesignId);
    }
}
